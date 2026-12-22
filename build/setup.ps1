param(
    [string]$Package = "$PSScriptRoot\..\out-workshop\deSwitcher",
    [string]$Out = "$PSScriptRoot\..\release"
)
$ErrorActionPreference = "Stop"
$root = (Resolve-Path "$PSScriptRoot\..").Path
$Package = (Resolve-Path $Package).Path
foreach ($f in "files.txt", "files.txt.sig") {
    if (-not (Test-Path (Join-Path $Package $f))) { throw "$f is missing in $Package. Sign the build first." }
}
$lines = [IO.File]::ReadAllLines((Join-Path $Package "files.txt"))
[xml]$props = Get-Content -Raw "$root\Directory.Build.props"
$version = $props.Project.PropertyGroup.Version
if ($lines[0] -ne "deSwitcher update $version") { throw "The package is '$($lines[0])', expected version $version." }

$work = Join-Path $root "src\Setup\obj\payload"
New-Item -ItemType Directory -Force $work, $Out | Out-Null
$zip = Join-Path $work "payload.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [System.IO.Compression.ZipFile]::Open($zip, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($name in @("files.txt", "files.txt.sig") + ($lines | Select-Object -Skip 1 | Where-Object { $_ } | ForEach-Object { $_.Substring(65) })) {
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $Package $name), $name.Replace("\", "/"), [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally { $archive.Dispose() }

$log = dotnet build "$root\src\Setup" -c Release "-p:PayloadZip=$zip"
if ($LASTEXITCODE -ne 0) { $log | Write-Host; throw "Setup did not build." }
$exe = Join-Path (Resolve-Path $Out).Path "deSwitcher-Setup.exe"
Copy-Item "$root\src\Setup\bin\Release\net48\deSwitcher-Setup.exe" $exe -Force
Write-Output "setup $version is ready: $exe"
