param([switch]$Apply)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot 'TextureNoise.cs') -ReferencedAssemblies @([System.Drawing.Bitmap].Assembly.Location,[System.Drawing.Size].Assembly.Location)
$root = (Resolve-Path '.').Path
$folder = Join-Path $root 'Assets/Resources/Materials/TestLobbyHospital'
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$source = Join-Path $root 'Assets/Resources/ItemArt/Materials/GalleryFloor.mat'
$names = @('HospitalTealWall','HospitalTealFloor')
$guids = @('a61b6ed7076945b2ae5e049f331bc897','60b36db92e65445a92d3443fac4490a0')
$texGuids = @('d1ffb2069f7347fcb03e84778c188610','92df966a223343f9a4c503831d1ab169')
for ($kind=0; $kind -lt 2; $kind++) {
  $name = $names[$kind]
  $bmp = [TextureNoise]::Make($kind)
  $png = Join-Path $folder ($name+'.png')
  $bmp.Save($png,[System.Drawing.Imaging.ImageFormat]::Png)
  $bmp.Dispose()
  @"
fileFormatVersion: 2
guid: $($texGuids[$kind])
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {}
  serializedVersion: 13
  mipmaps:
    mipMapMode: 0
    enableMipMap: 1
  isReadable: 0
  textureType: 0
  textureShape: 1
  sRGBTexture: 1
  alphaSource: 1
  wrapU: 0
  wrapV: 0
"@.TrimStart() | Set-Content -Path ($png+'.meta') -Encoding utf8
  $yaml = Get-Content $source -Raw
  $yaml = $yaml.Replace('m_Name: GalleryFloor','m_Name: '+$name)
  $yaml = [regex]::Replace($yaml,'(?m)(- _BaseMap:\r?\n\s*m_Texture: )\{fileID: 0\}',('$1{fileID: 2800000, guid: '+$texGuids[$kind]+', type: 3}'))
  if ($yaml -notmatch [regex]::Escape($texGuids[$kind])) { throw 'BaseMap replacement failed' }
  $yaml = $yaml.Replace('- _BaseColor: {r: 0.09, g: 0.12, b: 0.15, a: 1}', '- _BaseColor: {r: 1, g: 1, b: 1, a: 1}')
  $yaml = $yaml.Replace('- _Color: {r: 0.089999996, g: 0.11999995, b: 0.14999998, a: 1}', '- _Color: {r: 1, g: 1, b: 1, a: 1}')
  $yaml = $yaml.Replace('- _Smoothness: 0.5', '- _Smoothness: '+$(if($kind -eq 0){'0.12'}else{'0.17'}))
  $mat = Join-Path $folder ($name+'.mat')
  [System.IO.File]::WriteAllText($mat,$yaml)
  @"
fileFormatVersion: 2
guid: $($guids[$kind])
NativeFormatImporter:
  externalObjects: {}
  mainObjectFileID: 2100000
  userData:
  assetBundleName:
  assetBundleVariant:
"@.TrimStart() | Set-Content -Path ($mat+'.meta') -Encoding utf8
}
if ($Apply) {
  $prefabs = @('GalleryWall0p3x4x0p58','GalleryFloor')
  $old = @('df388f47da036ad43a43c2b031a7658e','45ae0175431485040a4586aba56bee1c')
  for ($i=0; $i -lt 2; $i++) {
    $path = Get-ChildItem 'Assets/Resources/Prefabs/LevelObjects' -Recurse -Filter ($prefabs[$i]+'.prefab') | Select-Object -First 1 -ExpandProperty FullName
    if (-not $path) { throw "Missing prefab $($prefabs[$i])" }
    $body = [System.IO.File]::ReadAllText($path)
    $needle = 'guid: '+$old[$i]+', type: 2'
    if (-not $body.Contains($needle)) { throw "Unexpected material reference in $path" }
    [System.IO.File]::WriteAllText($path,$body.Replace($needle,'guid: '+$guids[$i]+', type: 2'))
    Write-Output "Assigned $($names[$i]) to $path"
  }
}
