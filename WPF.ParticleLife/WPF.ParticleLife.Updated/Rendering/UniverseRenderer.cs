using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WPF.ParticleLife.Updated.Model;
using WPF.ParticleLife.Updated.Type;
using WPF.ParticleLife.Updated.ViewModel;

namespace WPF.ParticleLife.Updated.Rendering
{
    internal class UniverseRenderer : IDisposable
    {
        #region Fields

        private WriteableBitmap wBitmap;
        private int[] pixelBuffer;
        private readonly Dictionary<string, int[]> spriteCache = new Dictionary<string, int[]>();

        private PhysicsEngine physicsEngine;

        #endregion

        #region Properties

        public Dictionary<string, Dictionary<string, double>> Forces
        {
            get => forcesBacking;
            set
            {
                forcesBacking = value;
                RebuildForceMatrix();
            }
        }
        private Dictionary<string, Dictionary<string, double>> forcesBacking;

        // keep original Particles list for compatibility with the rest of the app
        public List<Particle> Particles { get; private set; } = new List<Particle>();

        public UniverseViewModel Universe { get; set; }

        private float[,] forceMatrix;
        private Dictionary<string, int> typeIndexMap;

        #endregion

        #region Methods

        public void Dispose()
        {
            wBitmap = null;
            pixelBuffer = null;
            spriteCache.Clear();
            physicsEngine = null;

            Particles.Clear();
            Particles = null;
        }

        private void RebuildForceMatrix()
        {
            if (forcesBacking == null) return;

            // create a consistent indexing for atom types (by name)
            var names = forcesBacking.Keys.ToList();
            typeIndexMap = new Dictionary<string, int>(names.Count);
            for (int i = 0; i < names.Count; i++) typeIndexMap[names[i]] = i;

            int n = names.Count;
            forceMatrix = new float[n, n];

            for (int i = 0; i < n; i++)
            {
                var rowName = names[i];
                var row = forcesBacking[rowName];

                for (int j = 0; j < n; j++)
                {
                    var colName = names[j];
                    if (row.TryGetValue(colName, out double val))
                        forceMatrix[i, j] = (float)val;
                    else
                        forceMatrix[i, j] = 0f;
                }
            }
        }

        public void DrawAtom(Atom atom)
        {
            // keep compatibility: draw onto pixelBuffer using sprite blit if initialized
            if (wBitmap == null) return;

            float diameterF = (float)Universe.Radius * 2f;
            int diameter = Math.Max(1, (int)Math.Round(diameterF));

            // get or create sprite for atom color and size
            string key = atom.Name + "_" + diameter;
            if (!spriteCache.TryGetValue(key, out int[] sprite))
            {
                var c = atom.Color;
                int argb = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
                sprite = CreateCircleSprite(diameter, argb);
                spriteCache[key] = sprite;
            }

            foreach (var p in atom.Particles)
            {
                BlitSprite((int)Math.Round((float)p.X), (int)Math.Round((float)p.Y), diameter, sprite);
            }
        }

        public void DrawParticle(float x, float y, float diameter, System.Drawing.SolidBrush color, System.Drawing.Pen border)
        {
            // compatibility shim - draw single particle using sprite cache
            if (wBitmap == null) return;

            int d = Math.Max(1, (int)Math.Round(diameter));
            var c = color.Color;
            int argb = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
            string key = "ad_hoc_" + argb + "_" + d;
            if (!spriteCache.TryGetValue(key, out int[] sprite))
            {
                sprite = CreateCircleSprite(d, argb);
                spriteCache[key] = sprite;
            }

            BlitSprite((int)Math.Round(x), (int)Math.Round(y), d, sprite);
        }

        public void Initialize(int height, int width)
        {
            // create WriteableBitmap and pixel buffer
            if (wBitmap != null)
            {
                wBitmap = null;
                pixelBuffer = null;
                spriteCache.Clear();
            }

            wBitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgra32, null);
            pixelBuffer = new int[width * height];

            // create / reset physics engine with current universe size and particle range
            double pr = Universe?.ParticleRange ?? 64;
            physicsEngine = new PhysicsEngine(width, height, (float)pr);
        }

        public void RemoveParticlesByName(string name)
        {
            int count = Particles.Count - 1;

            for (int i = count; i >= 0; i--)
            {
                if (Particles[i].Name == name)
                    Particles.RemoveAt(i);
            }
        }

        public BitmapSource Render()
        {
            if (wBitmap == null) return null;
            if (Universe == null) return null;

            int width = wBitmap.PixelWidth;
            int height = wBitmap.PixelHeight;

            // clear to background color
            var bg = Universe.BackgroundColorDrawing;
            int bgArgb = (bg.A << 24) | (bg.R << 16) | (bg.G << 8) | bg.B;
            for (int i = 0; i < pixelBuffer.Length; i++) pixelBuffer[i] = bgArgb;

            int diameter = Math.Max(1, (int)Math.Round(Universe.Radius * 2f));

            // ensure sprite cache for each atom color exists
            foreach (AtomViewModel atomVm in Universe.Atoms)
            {
                string key = atomVm.Name + "_" + diameter;
                if (!spriteCache.ContainsKey(key))
                {
                    var c = atomVm.Model.Color;
                    int argb = (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
                    spriteCache[key] = CreateCircleSprite(diameter, argb);
                }
            }

            // draw particles: iterate atoms and their particles (maintains original color grouping)
            foreach (AtomViewModel atomVm in Universe.Atoms)
            {
                string key = atomVm.Name + "_" + diameter;
                int[] sprite = spriteCache[key];

                foreach (var p in atomVm.Particles)
                {
                    int px = (int)Math.Round(p.X);
                    int py = (int)Math.Round(p.Y);
                    BlitSprite(px, py, diameter, sprite);
                }
            }

            // push pixel buffer to WriteableBitmap
            var rect = new Int32Rect(0, 0, width, height);
            int stride = width * 4;
            wBitmap.WritePixels(rect, pixelBuffer, stride, 0);

            return wBitmap;
        }

        // UpdateParticlePositions now uses the PhysicsEngine to compute positions.
        // It converts the List<Particle> into ParticleData[], calls the engine,
        // then writes back positions/velocities into the Particle objects.
        public void UpdateParticlePositions(double deltaMilliseconds)
        {
            if (Particles == null || Particles.Count == 0) return;
            if (Universe == null) return;

            // ensure physics engine exists and matches current universe parameters
            if (physicsEngine == null)
                physicsEngine = new PhysicsEngine((float)Universe.Width, (float)Universe.Height, (float)Universe.ParticleRange);

            int n = Particles.Count;
            var pData = new ParticleData[n];

            // map type names to indices; if unavailable, default to 0
            int defaultIndex = 0;
            if (typeIndexMap == null && Forces != null)
            {
                RebuildForceMatrix();
            }

            for (int i = 0; i < n; i++)
            {
                var p = Particles[i];
                pData[i].x = (float)p.X;
                pData[i].y = (float)p.Y;
                pData[i].vx = (float)p.VelocityX;
                pData[i].vy = (float)p.VelocityY;
                pData[i].name = p.Name;
                if (typeIndexMap != null && typeIndexMap.TryGetValue(p.Name, out int idx)) pData[i].typeIndex = idx;
                else pData[i].typeIndex = defaultIndex;
            }

            float deltaSeconds = (float)(deltaMilliseconds / 1000.0);

            // safe fallback if no force matrix is prepared
            var fm = forceMatrix ?? new float[1, 1];

            physicsEngine.Update(pData, fm, (float)Universe.Width, (float)Universe.Height, (float)Universe.ParticleRange, (float)Universe.Friction,
                (float)Universe.TimeFactor, (float)Universe.MaxVelocity, Universe.Wrap, deltaSeconds, (float)Universe.Diameter);

            // write results back to Particles list
            for (int i = 0; i < n; i++)
            {
                Particles[i].X = pData[i].x;
                Particles[i].Y = pData[i].y;
                Particles[i].VelocityX = pData[i].vx;
                Particles[i].VelocityY = pData[i].vy;
            }
        }

        #region Sprite helpers

        // Create a simple filled circle sprite as an int[] BGRA buffer (width = height = diameter).
        // Pixel format: 0xAARRGGBB is produced by (A<<24)|(R<<16)|(G<<8)|B but WriteableBitmap expects BGRA32,
        // yet WritePixels accepts Int32[] in the platform-endian format; the approach used here matches the earlier packing.
        private int[] CreateCircleSprite(int diameter, int argb)
        {
            int d = Math.Max(1, diameter);
            int r = d / 2;
            int cx = r;
            int cy = r;
            int[] sprite = new int[d * d];

            // precompute channel components in BGRA order for memory layout compatibility
            byte a = (byte)((argb >> 24) & 0xFF);
            byte rC = (byte)((argb >> 16) & 0xFF);
            byte gC = (byte)((argb >> 8) & 0xFF);
            byte bC = (byte)((argb) & 0xFF);

            int pixelValue = (a << 24) | (rC << 16) | (gC << 8) | bC;

            for (int y = 0; y < d; y++)
            {
                int dy = y - cy;
                int dy2 = dy * dy;
                for (int x = 0; x < d; x++)
                {
                    int dx = x - cx;
                    int dx2 = dx * dx;
                    if (dx2 + dy2 <= r * r)
                    {
                        sprite[y * d + x] = pixelValue;
                    }
                    else
                    {
                        sprite[y * d + x] = 0; // transparent
                    }
                }
            }

            return sprite;
        }

        private void BlitSprite(int destX, int destY, int diameter, int[] sprite)
        {
            if (sprite == null) return;
            if (wBitmap == null) return;

            int bmpW = wBitmap.PixelWidth;
            int bmpH = wBitmap.PixelHeight;
            int d = Math.Max(1, diameter);

            // destX/destY are treated as top-left coordinates (preserve original coordinate convention)
            int startX = destX;
            int startY = destY;

            int sx = 0;
            int sy = 0;

            // clipping
            if (startX < 0) sx = -startX;
            if (startY < 0) sy = -startY;

            int copyW = d - sx;
            int copyH = d - sy;

            if (startX + copyW > bmpW) copyW = bmpW - startX - sx;
            if (startY + copyH > bmpH) copyH = bmpH - startY - sy;

            if (copyW <= 0 || copyH <= 0) return;

            int dstRow = startY + sy;
            int srcRow = sy;

            for (int y = 0; y < copyH; y++)
            {
                int dstIndex = (dstRow + y) * bmpW + Math.Max(0, startX + sx);
                int srcIndex = (srcRow + y) * d + sx;

                // copy pixels, skip transparent (0) pixels
                for (int x = 0; x < copyW; x++)
                {
                    int px = sprite[srcIndex + x];
                    if (px != 0)
                        pixelBuffer[dstIndex + x] = px;
                }
            }
        }

        #endregion

        #endregion
    }
}
