param([Parameter(Mandatory=$true)][string]$InputFolder,[Parameter(Mandatory=$true)][string]$OutputFolder)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName WindowsBase,PresentationCore
$ids=@('abyss-glow','dusk-shore','quiet-blueprint')
$rows=@()
foreach($id in $ids){
  $matching=@('png','jpg','jpeg')|ForEach-Object { $p=Join-Path $InputFolder ($id+'.'+$_);if(Test-Path -LiteralPath $p -PathType Leaf){Get-Item -LiteralPath $p} }
  if(@($matching).Count -ne 1){throw ('Expected exactly one original asset: '+$id)}
  $file=@($matching)[0];$sourceHash=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
  $src=[IO.File]::OpenRead($file.FullName)
  try {
    $decoder=[Windows.Media.Imaging.BitmapDecoder]::Create($src,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
    $img=$decoder.Frames[0];$width=$img.PixelWidth;$height=$img.PixelHeight
    if($width -lt 800 -or $height -lt 400 -or $width -le $height){throw ('Unexpected source resolution: '+$id+' '+$width+'x'+$height)}
    $targetWidth=[Math]::Min(1600,$width);$k=$targetWidth/[double]$width
    $frame=$img
    if($k -lt 1){$frame=[Windows.Media.Imaging.TransformedBitmap]::new($img,[Windows.Media.ScaleTransform]::new($k,$k))}
    $encoder=[Windows.Media.Imaging.JpegBitmapEncoder]::new();$encoder.QualityLevel=88
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($frame))
    $out=Join-Path $OutputFolder ($id+'.jpg')
    $str=[IO.File]::Open($out,[IO.FileMode]::Create,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try{$encoder.Save($str)}finally{$str.Dispose()}
    $rows+=[PSCustomObject]@{Id=$id;SourceName=$file.Name;SourceSHA256=$sourceHash;SourceWidth=$width;SourceHeight=$height;PackagedSHA256=(Get-FileHash -LiteralPath $out).Hash;PackagedSize=(Get-Item -LiteralPath $out).Length;PackagedWidth=$frame.PixelWidth;PackagedHeight=$frame.PixelHeight}
  }finally{$src.Dispose()}
}
if(@($rows.SourceSHA256|Sort-Object -Unique).Count -ne 3 -or @($rows.PackagedSHA256|Sort-Object -Unique).Count -ne 3){throw 'Artwork not three distinct assets'}
$rows | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $OutputFolder 'art-manifest.json') -Encoding UTF8
$rows|Select-Object Id,SourceWidth,SourceHeight,PackagedWidth,PackagedHeight,PackagedSize|Format-Table -AutoSize
