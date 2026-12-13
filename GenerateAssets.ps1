Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$assetsDir = Join-Path $dir "assets"
$icoPath = Join-Path $dir "app.ico"
$icoSrc = Join-Path $assetsDir "icon_md.jpg"
$logoDarkSrc = Join-Path $assetsDir "logo_dark.jpg"
$logoLightSrc = Join-Path $assetsDir "logo_light.jpg"
$logoDarkOut = Join-Path $dir "logo_dark.png"
$logoLightOut = Join-Path $dir "logo_light.png"
$logoCutoutOut = Join-Path $dir "logo_cutout.png"
$avatarSrc = Join-Path $assetsDir "avatar.jpg"
$avatarOut = Join-Path $dir "avatar.png"
$sampleSrc = Join-Path $assetsDir "sample_game.jpg"
$sampleOut = Join-Path $dir "sample_game.jpg"

# 0. Prepare crisp 960x540 embedded sample game screenshot for Filter Showcase
if (Test-Path $sampleSrc) {
    $sOrig = [System.Drawing.Bitmap]::FromFile($sampleSrc)
    $sBmp = New-Object System.Drawing.Bitmap(960, 540, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $sg = [System.Drawing.Graphics]::FromImage($sBmp)
    $sg.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $sg.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $sg.DrawImage($sOrig, 0, 0, 960, 540)
    $sg.Dispose()
    $sOrig.Dispose()
    $jpgEnc = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" } | Select-Object -First 1
    $encParams = New-Object System.Drawing.Imaging.EncoderParameters(1)
    $encParams.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]88)
    $sBmp.Save($sampleOut, $jpgEnc, $encParams)
    $sBmp.Dispose()
}

# 1. Keep Maodu portrait avatar resource
if (Test-Path $avatarSrc) {
    $orig = [System.Drawing.Bitmap]::FromFile($avatarSrc)
    $avBmp = New-Object System.Drawing.Bitmap(256, 256, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($avBmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($orig, 0, 0, 256, 256)
    $g.Dispose()
    $orig.Dispose()
    $avBmp.Save($avatarOut, [System.Drawing.Imaging.ImageFormat]::Png)
    $avBmp.Dispose()
}

# Helper: macOS squircle crop
function Make-SquircleIcon([System.Drawing.Bitmap]$src, [int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.Clear([System.Drawing.Color]::Transparent)

    $pad = [float]($size * 0.015)
    $w = [float]($size - $pad * 2)
    $r = [float]($size * 0.225)

    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($pad, $pad, $r * 2, $r * 2, 180, 90)
    $path.AddArc($pad + $w - $r * 2, $pad, $r * 2, $r * 2, 270, 90)
    $path.AddArc($pad + $w - $r * 2, $pad + $w - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc($pad, $pad + $w - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()

    $g.SetClip($path)
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.ResetClip()

    $path.Dispose()
    $g.Dispose()
    return $bmp
}

# 2. Keep About-page clean dark squircle PNG unchanged
$srcDark = [System.Drawing.Bitmap]::FromFile($logoDarkSrc)
$dark256 = Make-SquircleIcon $srcDark 256
$dark256.Save($logoDarkOut, [System.Drawing.Imaging.ImageFormat]::Png)
$dark256.Dispose()
$srcDark.Dispose()

# 3. Generate transparent background-cutout & zoomed pea-pod PNG for top-left sidebar logo
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class CutoutHelper {
    public static void BuildCutoutPng(string srcPath, string dstPath, int outSize) {
        using (Bitmap orig = (Bitmap)Image.FromFile(srcPath)) {
            int w = 512, h = 512;
            using (Bitmap work = new Bitmap(w, h, PixelFormat.Format32bppArgb)) {
                using (Graphics g = Graphics.FromImage(work)) {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(orig, 0, 0, w, h);
                }

                BitmapData bd = work.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
                int len = Math.Abs(bd.Stride) * h;
                byte[] px = new byte[len];
                Marshal.Copy(bd.Scan0, px, 0, len);

                // Flood-fill outer white background from borders (protects inner white sparkle!)
                bool[] bg = new bool[w * h];
                Queue<int> q = new Queue<int>();
                Func<int, int, bool> isWhiteBg = (x, y) => {
                    int o = y * bd.Stride + x * 4;
                    int b = px[o], gr = px[o + 1], r = px[o + 2];
                    int minC = Math.Min(r, Math.Min(gr, b));
                    int maxC = Math.Max(r, Math.Max(gr, b));
                    return (minC >= 232 && (maxC - minC) <= 22);
                };

                for (int x = 0; x < w; x++) {
                    if (isWhiteBg(x, 0)) { bg[x] = true; q.Enqueue(x); }
                    if (isWhiteBg(x, h - 1)) { bg[(h - 1) * w + x] = true; q.Enqueue((h - 1) * w + x); }
                }
                for (int y = 0; y < h; y++) {
                    if (!bg[y * w] && isWhiteBg(0, y)) { bg[y * w] = true; q.Enqueue(y * w); }
                    int ri = y * w + (w - 1);
                    if (!bg[ri] && isWhiteBg(w - 1, y)) { bg[ri] = true; q.Enqueue(ri); }
                }

                int[] dx = new int[] { 1, -1, 0, 0 };
                int[] dy = new int[] { 0, 0, 1, -1 };
                while (q.Count > 0) {
                    int cur = q.Dequeue();
                    int cx = cur % w, cy = cur / w;
                    for (int d = 0; d < 4; d++) {
                        int nx = cx + dx[d], ny = cy + dy[d];
                        if (nx >= 0 && nx < w && ny >= 0 && ny < h) {
                            int ni = ny * w + nx;
                            if (!bg[ni] && isWhiteBg(nx, ny)) {
                                bg[ni] = true;
                                q.Enqueue(ni);
                            }
                        }
                    }
                }

                // Clear background alpha + soften 1px anti-alias fringe & compute tight foreground bounding box
                int minX = w, minY = h, maxX = 0, maxY = 0;
                for (int y = 0; y < h; y++) {
                    for (int x = 0; x < w; x++) {
                        int idx = y * w + x;
                        int o = y * bd.Stride + x * 4;
                        if (bg[idx]) {
                            px[o + 3] = 0;
                        } else {
                            // Soften 1px white halo adjacent to background
                            bool nearBg = false;
                            for (int d = 0; d < 4; d++) {
                                int nx = x + dx[d], ny = y + dy[d];
                                if (nx >= 0 && nx < w && ny >= 0 && ny < h && bg[ny * w + nx]) { nearBg = true; break; }
                            }
                            if (nearBg) {
                                int b = px[o], gr = px[o + 1], r = px[o + 2];
                                int minC = Math.Min(r, Math.Min(gr, b));
                                if (minC > 210) px[o + 3] = (byte)Math.Max(0, (255 - minC) * 5);
                            }
                            if (px[o + 3] > 24) {
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                            }
                        }
                    }
                }
                Marshal.Copy(px, 0, bd.Scan0, len);
                work.UnlockBits(bd);

                // Tightly crop & zoom pea-pod to fill 94% of square output canvas
                int cw = Math.Max(1, maxX - minX + 1);
                int ch = Math.Max(1, maxY - minY + 1);
                float scale = (outSize * 0.94f) / Math.Max(cw, ch);
                float dw = cw * scale;
                float dh = ch * scale;
                float ox = (outSize - dw) / 2f;
                float oy = (outSize - dh) / 2f;

                using (Bitmap finalBmp = new Bitmap(outSize, outSize, PixelFormat.Format32bppArgb)) {
                    using (Graphics g = Graphics.FromImage(finalBmp)) {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.Clear(Color.Transparent);
                        g.DrawImage(work, new RectangleF(ox, oy, dw, dh), new RectangleF(minX, minY, cw, ch), GraphicsUnit.Pixel);
                    }
                    finalBmp.Save(dstPath, ImageFormat.Png);
                }
            }
        }
    }
}
"@ -ErrorAction SilentlyContinue

[CutoutHelper]::BuildCutoutPng($logoLightSrc, $logoCutoutOut, 256)

$srcLight = [System.Drawing.Bitmap]::FromFile($logoLightSrc)
$light256 = Make-SquircleIcon $srcLight 256
$light256.Save($logoLightOut, [System.Drawing.Imaging.ImageFormat]::Png)
$light256.Dispose()
$srcLight.Dispose()

# 4. Build multi-res Windows ICO from the new MD-watermark pea-pod icon!
$srcIco = [System.Drawing.Bitmap]::FromFile($icoSrc)
$sizes = @(16, 32, 48, 256)
$pngList = New-Object System.Collections.Generic.List[byte[]]
foreach ($s in $sizes) {
    $bmp = Make-SquircleIcon $srcIco $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngList.Add($ms.ToArray())
    $ms.Dispose()
    $bmp.Dispose()
}
$srcIco.Dispose()

$fs = New-Object System.IO.FileStream($icoPath, [System.IO.FileMode]::Create)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $pngList[$i]
    $bw.Write([byte]($(if ($s -eq 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -eq 256) { 0 } else { $s })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([UInt16]1)
    $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($data in $pngList) { $bw.Write($data) }
$bw.Dispose()
$fs.Dispose()
Write-Host "Icons generated cleanly: MD-watermark app.ico, About logo_dark.png & zoomed cutout logo_cutout.png"
