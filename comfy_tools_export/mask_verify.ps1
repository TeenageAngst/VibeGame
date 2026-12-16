param(
    [Parameter(Mandatory = $true)][string]$Source,
    [Parameter(Mandatory = $true)][string]$Edited,
    [Parameter(Mandatory = $true)][string]$Mask,
    [Parameter(Mandatory = $true)][string]$OutDiff,
    [int]$Threshold = 8,
    [int]$Feather = 8
)
# Verify a masked edit against its source: the preserve-composite must keep everything
# outside the mask pixel-near-identical, and the edit must actually change something
# inside. Writes a diff map (red = changed inside mask, blue = leak outside mask) and
# prints numeric verdicts. Per-pixel work in compiled C# over LockBits, like match_colors.
#
# Feather note: -Feather blends the edit over a soft band straddling the mask edge, so
# pixels just outside the mask legitimately shift slightly. Pixels within Feather+2 of
# the mask are treated as the blend band (excluded from leak counts and shown grey);
# leaks are only counted in the core region beyond it, where the composite must be exact.
$ErrorActionPreference = 'Stop'
if ($Threshold -lt 0) { throw "-Threshold must be >= 0" }
if ($Feather -lt 0) { throw "-Feather must be >= 0" }

$code = @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class MaskVerify
{
    public static string Run(string srcPath, string editPath, string maskPath, string diffPath,
                             int threshold, int feather)
    {
        using (Bitmap src = new Bitmap(srcPath))
        using (Bitmap edit = new Bitmap(editPath))
        using (Bitmap mask = new Bitmap(maskPath))
        {
            if (edit.Width != src.Width || edit.Height != src.Height)
                return string.Format("SIZE MISMATCH: edited {0}x{1} vs source {2}x{3}",
                    edit.Width, edit.Height, src.Width, src.Height);
            if (mask.Width != src.Width || mask.Height != src.Height)
                return string.Format("SIZE MISMATCH: mask {0}x{1} vs source {2}x{3}",
                    mask.Width, mask.Height, src.Width, src.Height);

            int sS, sE, sM;
            byte[] sb = Buf(src, out sS);
            byte[] eb = Buf(edit, out sE);
            byte[] mb = Buf(mask, out sM);

            int w = src.Width, h = src.Height, npix = w * h;
            bool[] inMask = new bool[npix];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int mo = y * sM + x * 4;
                    inMask[y * w + x] = Math.Max(mb[mo], Math.Max(mb[mo + 1], mb[mo + 2])) > 128;
                }

            // Blend band = pixels within feather+2 of the mask. Multi-source
            // BFS (8-neighbourhood) is O(npix); repeated dilation passes were
            // O(band * npix) and crawled on 8MP canvases at high feather.
            int band = feather + 2;
            int[] dist = new int[npix];
            int[] queue = new int[npix];
            int qh = 0, qt = 0;
            for (int i = 0; i < npix; i++)
            {
                dist[i] = inMask[i] ? 0 : -1;
                if (inMask[i]) queue[qt++] = i;
            }
            while (qh < qt)
            {
                int curPx = queue[qh++];
                int cd = dist[curPx];
                if (cd >= band) continue;
                int cx = curPx % w, cy = curPx / w;
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int yy = cy + dy, xx = cx + dx;
                        if (yy < 0 || yy >= h || xx < 0 || xx >= w) continue;
                        int ni = yy * w + xx;
                        if (dist[ni] < 0) { dist[ni] = cd + 1; queue[qt++] = ni; }
                    }
            }
            bool[] cur = new bool[npix];
            for (int i = 0; i < npix; i++) cur[i] = dist[i] >= 0 && dist[i] <= band;

            Bitmap diff = new Bitmap(w, h);
            Rectangle rect = new Rectangle(0, 0, w, h);
            BitmapData dd = diff.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] db = new byte[dd.Stride * h];
            int sD = dd.Stride;

            long nIn = 0, nOut = 0, nOutCore = 0, nChanged = 0, nLeak = 0;
            double sumIn = 0, sumOutCore = 0;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int oS = y * sS + x * 4;
                    int oE = y * sE + x * 4;
                    int d = Math.Max(Math.Abs(sb[oS] - eb[oE]),
                            Math.Max(Math.Abs(sb[oS + 1] - eb[oE + 1]),
                                     Math.Abs(sb[oS + 2] - eb[oE + 2])));
                    int r, g, b;
                    if (inMask[y * w + x])
                    {
                        nIn++; sumIn += d;
                        if (d > threshold) { nChanged++; r = 255; g = 60; b = 60; }
                        else { r = 45; g = 45; b = 45; }
                    }
                    else
                    {
                        bool core = !cur[y * w + x];
                        nOut++;
                        // Mean must cover the same core pixels as the denominator;
                        // summing the feather band in too inflated the drift number.
                        if (core) { nOutCore++; sumOutCore += d; }
                        if (d > threshold && core) { nLeak++; r = 60; g = 120; b = 255; }
                        else if (d > threshold) { r = 90; g = 90; b = 60; }  // feather band shift, expected
                        else { r = 18; g = 18; b = 18; }
                    }
                    int oD = y * sD + x * 4;
                    // Format32bppArgb memory order is B,G,R,A - writing r,g,b here
                    // swapped red/blue in the diff map (leaks showed as edits).
                    db[oD] = (byte)b; db[oD + 1] = (byte)g; db[oD + 2] = (byte)r; db[oD + 3] = 255;
                }
            }
            Marshal.Copy(db, 0, dd.Scan0, db.Length);
            diff.UnlockBits(dd);
            diff.Save(diffPath, ImageFormat.Png);
            diff.Dispose();

            double meanOut = nOutCore > 0 ? sumOutCore / nOutCore : 0;
            double meanIn = nIn > 0 ? sumIn / nIn : 0;
            double pctChanged = nIn > 0 ? 100.0 * nChanged / nIn : 0;
            double pctLeak = nOutCore > 0 ? 100.0 * nLeak / nOutCore : 0;
            string preserve = (meanOut < 1.0 && pctLeak < 0.05) ? "PRESERVE OK" : "PRESERVE DRIFT";
            string effect = pctChanged > 1.0 ? "EDIT APPLIED" : "EDIT NO-OP";
            return string.Format(
                "preserve: mean |diff| {0:F2}/255 outside core, leaks {1} ({2:F3}%) -> {3}\n" +
                "edit:     mean |diff| {4:F2}/255 inside mask, changed {5} px ({6:F1}% of mask) -> {7}\n" +
                "band:     {9}px blend band (feather+2) around mask excluded from leak counts\n" +
                "diff map: {8}  (red = changed inside, blue = core leak, olive = band shift, grey = untouched)",
                meanOut, nLeak, pctLeak, preserve,
                meanIn, nChanged, pctChanged, effect, diffPath, band);
        }
    }

    static byte[] Buf(Bitmap b, out int stride)
    {
        Rectangle rect = new Rectangle(0, 0, b.Width, b.Height);
        BitmapData bd = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] buf = new byte[bd.Stride * b.Height];
        Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
        b.UnlockBits(bd);
        stride = bd.Stride;
        return buf;
    }
}
'@

Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.Drawing')
Write-Output ([MaskVerify]::Run($Source, $Edited, $Mask, $OutDiff, $Threshold, $Feather))