$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot
$build = Join-Path $project '.build'
$output = Join-Path $project 'dist'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'

if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler could not be found.'
}
New-Item -ItemType Directory -Path $build, $output -Force | Out-Null

python (Join-Path $PSScriptRoot 'package.py')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
python (Join-Path $PSScriptRoot 'make-icons.py')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$runningIcon = Join-Path $build 'LibreTV-running.ico'
$idleIcon = Join-Path $build 'LibreTV-idle.ico'
$bundle = Join-Path $build 'portable.zip'
$bundleId = Join-Path $build 'portable.id'
$executable = Join-Path $output 'LibreTV-Portable.exe'
$source = Join-Path $project 'src'

& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 `
    /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll `
    /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll `
    "/win32icon:$runningIcon" "/resource:$runningIcon,LibreTV-running.ico" "/resource:$idleIcon,LibreTV-idle.ico" `
    "/resource:$bundle,portable.zip" "/resource:$bundleId,portable.id" "/out:$executable" `
    (Join-Path $source 'LibreTVLauncher.cs') (Join-Path $source 'LibreTVStandalone.cs') `
    (Join-Path $source 'LibreTVLocalEndpoint.cs')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host "Built $executable"
