using System;
using System.Drawing;

public static class TextureNoise
{
    static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            uint n = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            n = (n ^ (n >> 13)) * 1274126177u;
            return (n ^ (n >> 16)) / (double)uint.MaxValue;
        }
    }

    static double Noise(double x, double y, int seed)
    {
        int ix = (int)Math.Floor(x), iy = (int)Math.Floor(y);
        double fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Hash(ix, iy, seed), b = Hash(ix + 1, iy, seed);
        double c = Hash(ix, iy + 1, seed), d = Hash(ix + 1, iy + 1, seed);
        return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy;
    }

    static int Clamp(double n) => (int)Math.Max(0, Math.Min(255, n));

    public static Bitmap Make(int kind)
    {
        var bitmap = new Bitmap(512, 512);
        for (int y = 0; y < 512; y++)
        for (int x = 0; x < 512; x++)
        {
            double large = Noise(x / 135.0, y / 120.0, 11);
            double middle = Noise(x / 40.0, y / 37.0, 31);
            double fine = Noise(x / 9.0, y / 9.0, 71);
            double grain = (Hash(x, y, 113) - .5) * 12;
            int r, g, b;
            if (kind == 0)
            {
                bool teal = y >= 205;
                double grime = Math.Max(0, .60 - large) * 75 + Math.Max(0, .44 - middle) * 29;
                double wear = Math.Max(0, fine - .73) * 55;
                double seam = Math.Abs(y - 205) < 3 ? 25 : 0;
                // Thin runoff follows the worn divider, varying with broad horizontal noise.
                double drip = teal && y < 320 && Noise(x / 10.0, 0, 93) > .72
                    ? (320 - y) / 115.0 * 17 : 0;
                if (teal)
                {
                    r = Clamp(37 - grime * .49 + wear + grain);
                    g = Clamp(79 - grime * .67 + wear + grain);
                    b = Clamp(78 - grime * .66 + wear + grain);
                }
                else
                {
                    r = Clamp(143 - grime + wear + grain);
                    g = Clamp(143 - grime + wear + grain);
                    b = Clamp(135 - grime + wear + grain);
                }
                r = Clamp(r - seam - drip); g = Clamp(g - seam - drip); b = Clamp(b - seam - drip);
            }
            else
            {
                double mottling = (large - .5) * 43 + (middle - .5) * 20 + (fine - .5) * 8;
                double scuff = Math.Max(0, Noise(x / 32.0, y / 5.0, 79) - .76) * 28;
                r = Clamp(73 + mottling + scuff + grain);
                g = Clamp(76 + mottling + scuff + grain);
                b = Clamp(75 + mottling + scuff + grain);
            }
            bitmap.SetPixel(x, y, Color.FromArgb(r, g, b));
        }
        return bitmap;
    }
}
