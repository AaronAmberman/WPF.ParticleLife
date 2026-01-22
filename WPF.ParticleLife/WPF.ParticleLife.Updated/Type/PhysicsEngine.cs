using System;
using System.Collections.Generic;

namespace WPF.ParticleLife.Updated.Type
{
    internal sealed class PhysicsEngine
    {
        #region Fields

        private readonly int _cols;
        private readonly int _rows;
        private readonly float _cellSize;
        private readonly List<int>[] _cells;

        #endregion

        #region Constructors

        public PhysicsEngine(float width, float height, float particleRange)
        {
            _cellSize = Math.Max(1f, particleRange);
            _cols = Math.Max(1, (int)Math.Ceiling(width / _cellSize));
            _rows = Math.Max(1, (int)Math.Ceiling(height / _cellSize));
            _cells = new List<int>[_cols * _rows];
            for (int i = 0; i < _cells.Length; i++) _cells[i] = new List<int>(16);
        }

        #endregion

        #region Methods

        private int CellIndex(int cx, int cy) => cy * _cols + cx;

        private void ClearCells()
        {
            for (int i = 0; i < _cells.Length; i++)
                _cells[i].Clear();
        }

        private void AddToCell(int particleIndex, float x, float y)
        {
            int cx = (int)(x / _cellSize);
            int cy = (int)(y / _cellSize);

            if (cx < 0) cx = 0;
            else if (cx >= _cols) cx = _cols - 1;

            if (cy < 0) cy = 0;
            else if (cy >= _rows) cy = _rows - 1;

            _cells[CellIndex(cx, cy)].Add(particleIndex);
        }

        // deltaSeconds is in seconds
        // particleDiameter is used to compute effective drawable area for top-left particle coords
        // added optional forceScale (default 1f) to amplify forces without changing the matrix
        public void Update(ParticleData[] particles, float[,] forces, float width, float height, float particleRange,
            float friction, float timeFactor, float maxVelocity, bool wrap, float deltaSeconds, float particleDiameter, float forceScale = 1f)
        {
            if (particles == null || particles.Length == 0) return;

            ClearCells();

            for (int i = 0; i < particles.Length; i++)
            {
                AddToCell(i, particles[i].x, particles[i].y);
            }

            float particleRangeSq = particleRange * particleRange;

            // effective drawable area for top-left particle coordinates
            float effWidth = Math.Max(1f, width - particleDiameter);
            float effHeight = Math.Max(1f, height - particleDiameter);

            // treat timeFactor as a speed multiplier: dtScaled = dt * timeFactor
            float dtScaled = deltaSeconds * Math.Max(0f, timeFactor);

            for (int i = 0; i < particles.Length; i++)
            {
                ref ParticleData src = ref particles[i];

                float accX = 0f;
                float accY = 0f;

                int cx = (int)(src.x / _cellSize);
                int cy = (int)(src.y / _cellSize);

                int minCx = Math.Max(0, cx - 1);
                int maxCx = Math.Min(_cols - 1, cx + 1);
                int minCy = Math.Max(0, cy - 1);
                int maxCy = Math.Min(_rows - 1, cy + 1);

                for (int ncx = minCx; ncx <= maxCx; ncx++)
                {
                    for (int ncy = minCy; ncy <= maxCy; ncy++)
                    {
                        List<int> bucket = _cells[CellIndex(ncx, ncy)];
                        for (int bi = 0; bi < bucket.Count; bi++)
                        {
                            int j = bucket[bi];
                            if (j == i) continue;

                            ParticleData tgt = particles[j];

                            float dx = src.x - tgt.x;
                            float dy = src.y - tgt.y;

                            if (Math.Abs(dx) > particleRange || Math.Abs(dy) > particleRange) continue;

                            float distSq = dx * dx + dy * dy;
                            if (distSq <= 0f || distSq > particleRangeSq) continue;

                            float dist = MathF.Sqrt(distSq);

                            float f = 0f;
                            try
                            {
                                f = forces[src.typeIndex, tgt.typeIndex];
                            }
                            catch
                            {
                                f = 0f;
                            }

                            // apply forceScale to allow quick global tuning
                            float inv = 1f / dist;
                            accX += dx * f * inv * forceScale;
                            accY += dy * f * inv * forceScale;
                        }
                    }
                }

                // Semi-implicit Euler integration
                // update velocity using acceleration
                src.vx += accX * dtScaled;
                src.vy += accY * dtScaled;

                // apply exponential damping so friction is frame-rate independent:
                // damping = exp(-friction * dtScaled)
                float damping = 1f;
                if (friction > 0f)
                {
                    damping = MathF.Exp(-friction * dtScaled);
                }

                src.vx *= damping;
                src.vy *= damping;

                // clamp velocity magnitude component-wise
                if (src.vx > maxVelocity) src.vx = maxVelocity;
                else if (src.vx < -maxVelocity) src.vx = -maxVelocity;

                if (src.vy > maxVelocity) src.vy = maxVelocity;
                else if (src.vy < -maxVelocity) src.vy = -maxVelocity;

                // update positions using dtScaled
                float nxPos = src.x + src.vx * dtScaled;
                float nyPos = src.y + src.vy * dtScaled;

                if (wrap)
                {
                    // wrap within effective area for top-left coordinates
                    if (nxPos < 0f) nxPos += effWidth;
                    else if (nxPos > effWidth) nxPos -= effWidth;

                    if (nyPos < 0f) nyPos += effHeight;
                    else if (nyPos > effHeight) nyPos -= effHeight;
                }
                else
                {
                    if (nxPos < 0f)
                    {
                        nxPos = 0f;
                        src.vx = -src.vx;
                    }
                    else if (nxPos > effWidth)
                    {
                        nxPos = effWidth;
                        src.vx = -src.vx;
                    }

                    if (nyPos < 0f)
                    {
                        nyPos = 0f;
                        src.vy = -src.vy;
                    }
                    else if (nyPos > effHeight)
                    {
                        nyPos = effHeight;
                        src.vy = -src.vy;
                    }
                }

                src.x = nxPos;
                src.y = nyPos;
            }
        }

        #endregion
    }
}
