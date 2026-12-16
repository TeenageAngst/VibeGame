param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Reference,
    [Parameter(Mandatory = $true)][string]$Out
)
# Undo generational color drift: per-channel affine (mean/std) match of Source onto
# Reference via 256-entry LUTs, applied in compiled C# over LockBits. VAE round-trips
# push images warm/saturated; this pulls global color statistics back to the reference
# palette. Banding/artifacts are NOT fixed (not a color-statistics problem).
$ErrorActionPreference = 'Stop'

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class ColorMatch
{
    public static void Run(string srcPath, string refPath, string outPath)
    {
        using (Bitmap src = new Bitmap(srcPath))
        using (Bitmap refB = new Bitmap(refPath))
        {
            double[] smean, sstd, rmean, rstd;
            Stats(src, out smean, out sstd);
            Stats(refB, out rmean, out rstd);
            int[] lutR = Lut(smean[0], sstd[0], rmean[0], rstd[0]);
            int[] lutG = Lut(smean[1], sstd[1], rmean[1], rstd[1]);
            int[] lutB = Lut(smean[2], sstd[2], rmean[2], rstd[2]);

            Rectangle rect = new Rectangle(0, 0, src.Width, src.Height);
            BitmapData bd = src.LockBits(rect, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
            byte[] buf = new byte[bd.Stride * src.Height];
            Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
            src.UnlockBits(bd);
            for (int off = 0; off < buf.Length; off += 4)
            {
                buf[off]     = (byte)lutB[buf[off]];
                buf[off + 1] = (byte)lutG[buf[off + 1]];
                buf[off + 2] = (byte)lutR[buf[off + 2]];
            }
            bd = src.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(buf, 0, bd.Scan0, buf.Length);
            src.UnlockBits(bd);
            src.Save(outPath, ImageFormat.Png);
        }
    }

    static void Stats(Bitmap b, out double[] mean, out double[] std)
    {
        double[] sum = new double[3];
        double[] sq = new double[3];
        long n = 0;
        for (int y = 0; y < b.Height; y += 2)
        {
            for (int x = 0; x < b.Width; x += 2)
            {
                Color p = b.GetPixel(x, y);
                sum[0] += p.R; sq[0] += (double)p.R * p.R;
                sum[1] += p.G; sq[1] += (double)p.G * p.G;
                sum[2] += p.B; sq[2] += (double)p.B * p.B;
                n++;
            }
        }
        mean = new double[3];
        std = new double[3];
        for (int c = 0; c < 3; c++)
        {
            mean[c] = sum[c] / n;
            double var = Math.Max(1e-6, (sq[c] / n) - (mean[c] * mean[c]));
            std[c] = Math.Sqrt(var);
        }
    }

    static int[] Lut(double sm, double ss, double rm, double rs)
    {
        double scale = rs / ss;
        int[] lut = new int[256];
        for (int i = 0; i < 256; i++)
        {
            double v = (i - sm) * scale + rm;
            if (v < 0) v = 0;
            if (v > 255) v = 255;
            lut[i] = (int)Math.Round(v);
        }
        return lut;
    }
}
'@

Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.Drawing')
[ColorMatch]::Run($Source, $Reference, $Out)
Write-Output ("matched {0} -> {1}" -f (Split-Path $Source -Leaf), (Split-Path $Out -Leaf))