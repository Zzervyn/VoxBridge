$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$all=@(16,24,32,48,64,128,256)
$out=[System.IO.BinaryWriter]::new([IO.File]::Create((Join-Path $PSScriptRoot 'VoxBridge.ico')))
$out.Write([Int16]0); $out.Write([Int16]1); $out.Write([Int16]$all.Length)
$offset=[int](6+16*$all.Length)
$data=[IO.MemoryStream]::new()
foreach($size in $all) {
    $bmp=[Drawing.Bitmap]::new(4*$size,4*$size)
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.ScaleTransform($size/16.0,$size/16.0)
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(2,2,32,32,180,90); $path.AddArc(30,2,32,32,270,90);$path.AddArc(30,30,32,32,0,90);$path.AddArc(2,30,32,32,90,90);$path.CloseFigure()
    $brush=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(16,0),[Drawing.Point]::new(50,62),[Drawing.ColorTranslator]::FromHtml('#AF93FF'),[Drawing.ColorTranslator]::FromHtml('#6445E8'))
    $g.FillPath($brush,$path)
    $pen=[Drawing.Pen]::new([Drawing.Color]::White,5)
    $pen.StartCap=$pen.EndCap=[Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
    $pts=[Drawing.Point[]]@([Drawing.Point]::new(12,33),[Drawing.Point]::new(19,33),[Drawing.Point]::new(25,18),[Drawing.Point]::new(34,46),[Drawing.Point]::new(41,25),[Drawing.Point]::new(45,33),[Drawing.Point]::new(52,33))
    $g.DrawLines($pen,$pts)
    $small=[Drawing.Bitmap]::new($size,$size)
    $down=[Drawing.Graphics]::FromImage($small)
    $down.InterpolationMode=[Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $down.DrawImage($bmp,0,0,$size,$size)
    $start=$data.Position
    $small.Save($data,[Drawing.Imaging.ImageFormat]::Png)
    $out.Write([byte]($size%256));$out.Write([byte]($size%256));$out.Write([int16]0);$out.Write([int16]1);$out.Write([int16]32)
    $out.Write([int]($data.Position-$start));$out.Write([int]($offset+$start))
    foreach($d in @($g,$pen,$path,$brush,$down,$small,$bmp)){$d.Dispose()}
}
$out.Write($data.ToArray());$out.Close();$data.Dispose()
