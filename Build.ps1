$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
New-Item -ItemType Directory -Path (Join-Path $PSScriptRoot 'bin') -Force | Out-Null
Add-Type -AssemblyName System.Drawing
# Original two-way arrows drawn on a dark square in five system icon sizes.
$sizes = @(16,24,32,48,64)
$offset = 6 + 16 * $sizes.Count
$stream = [IO.MemoryStream]::new()
$writer = [IO.BinaryWriter]::new($stream)
$writer.Write([UInt16]0)
$writer.Write([UInt16]1)
$writer.Write([UInt16]$sizes.Count)
$frames = @()
foreach ($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.ScaleTransform(($size/16),($size/16))
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $bg = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(14,39,59))
    $blue = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(55,225,199))
    $g.FillRectangle($bg,0,0,16,16)
    $path = [Drawing.PointF[]]@([Drawing.PointF]::new(2,4),[Drawing.PointF]::new(10,4),[Drawing.PointF]::new(10,1.3),[Drawing.PointF]::new(14.5,5),[Drawing.PointF]::new(10,8.7),[Drawing.PointF]::new(10,6),[Drawing.PointF]::new(2,6))
    $g.FillPolygon($blue,$path)
    $g.TranslateTransform(16,16)
    $g.RotateTransform(180)
    $g.FillPolygon([Drawing.Brushes]::White,$path)
    $mem = [IO.MemoryStream]::new()
    $bmp.Save($mem,[Drawing.Imaging.ImageFormat]::Png)
    $frames += ,$mem.ToArray()
    $writer.Write([byte]$size);$writer.Write([byte]$size);$writer.Write([UInt16]0)
    $writer.Write([UInt16]1);$writer.Write([UInt16]32)
    $writer.Write([Int32]$mem.Length);$writer.Write([Int32]$offset)
    $offset += $mem.Length
    $mem.Dispose();$g.Dispose();$bmp.Dispose();$blue.Dispose();$bg.Dispose()
}
foreach ($frame in $frames) { $writer.Write([byte[]]$frame) }
$writer.Flush()
[IO.File]::WriteAllBytes((Join-Path $PSScriptRoot 'bin\Switch.ico'),$stream.ToArray())
$writer.Dispose()
$stream.Dispose()
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /codepage:65001 /optimize+ /platform:anycpu /target:winexe /win32icon:bin\Switch.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:Microsoft.CSharp.dll /out:bin\MO27Q28GR-KVM.exe MonitorLink.cs Tray.cs
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
} finally {
    Pop-Location
}
