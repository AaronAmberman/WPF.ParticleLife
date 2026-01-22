using System.Collections.Generic;

namespace WPF.ParticleLife.Updated.Model
{
    internal class Universe
    {
        #region Properties

        public List<Atom> Atoms { get; set; } = new List<Atom>();

        public int ParticleCount { get; set; } = 100;

        public double ForceRange { get; set; } = 100.0f;

        public double Friction { get; set; } = 0.5f;

        public double Height { get; set; }

        public double MaxVelocity { get; set; } = 50.0f;

        public double ParticleRange { get; set; } = 250.0f;

        public double Radius { get; set; } = 3.0f;

        public double TimeFactor { get; set; } = 1.0f;

        public double Width { get; set; }

        public bool Wrap { get; set; } = true;

        #endregion
    }
}
