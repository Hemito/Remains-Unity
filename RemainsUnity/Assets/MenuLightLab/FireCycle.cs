using System;

namespace Remains.Experiments
{
    public static class FireCycle
    {
        public const int Columns = 12, Rows = 12, FrameCount = Columns * Rows, Fps = 24;
        public const int Width = 160, Height = 224;
        public const double Duration = (double)FrameCount / Fps;
        public static double Phase(double seconds) { return 2*Math.PI*(seconds%Duration)/Duration; }
        public static double Lean(double p) { return .48*Math.Sin(p)+.31*Math.Sin(3*p+1)+.21*Math.Sin(5*p); }
        public static double Heat(double p) { return .46*Math.Sin(2*p)+.34*Math.Sin(5*p+1)+.20*Math.Sin(9*p+2); }

        // Разные интервалы между порывами, при этом первая и последняя точки совпадают.
        static double Noise(double phase, int count, double seed)
        {
            double x = phase*count/(2*Math.PI);
            int i = (int)Math.Floor(x);
            double u = x-i;
            double a = Math.Sin((i%count)*73.73+seed)*43758.5453;
            double b = Math.Sin(((i+1)%count)*73.73+seed)*43758.5453;
            double blend = u*u*(3-2*u);
            return 2*((a-Math.Floor(a))*(1-blend)+(b-Math.Floor(b))*blend)-1;
        }

        public static double Sway(double p) { return .58*Lean(p)+.42*Noise(p,21,3.8); }
        public static double Flicker(double p) { return .48*Heat(p)+.34*Noise(p,27,.73)+.18*Noise(p,61,1.6); }
    }
}
