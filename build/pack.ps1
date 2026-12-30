param([string]$Out = "$PSScriptRoot\..\out")
$ErrorActionPreference = "Stop"
$root = Resolve-Path "$PSScriptRoot\.."
$cfg = "Release"

foreach ($p in "Boot", "Compiler", "Runtime", "Modes", "Legacy", "Shim", "Patcher") {
    $log = dotnet build "$root\src\$p" -c $cfg
    if ($LASTEXITCODE -ne 0) { $log | Write-Host; throw "$p did not build. Nothing was packed." }
}

if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Force $Out | Out-Null
$homeDir = Join-Path $Out "deSwitcher"
$comp = Join-Path $homeDir "Compiler"
New-Item -ItemType Directory -Force $homeDir, $comp | Out-Null

Copy-Item "$root\src\Patcher\bin\$cfg\net48\*" $homeDir -Recurse -Force

Copy-Item "$root\src\Boot\bin\$cfg\net472\deSwitcher.Boot.dll" $homeDir -Force

Copy-Item "$root\build\doorstop" (Join-Path $homeDir "Doorstop") -Recurse -Force
Copy-Item "$root\build\sounds" (Join-Path $homeDir "Sounds") -Recurse -Force
Copy-Item "$root\build\readme\*" $Out -Force
Copy-Item "$root\build\doorstop\version.dll", "$root\build\doorstop\doorstop_config.ini" $Out -Force

$runtime = "$root\src\Modes\bin\$cfg\net472"
foreach ($f in "deSwitcher.Runtime.dll", "deSwitcher.Core.dll", "deSwitcher.Modes.dll", "deSwitcher.Shim.dll", "0Harmony.dll", "Mono.Cecil.dll", "Mono.Cecil.Rocks.dll", "Mono.Cecil.Mdb.dll", "Mono.Cecil.Pdb.dll") {
    if (Test-Path "$runtime\$f") { Copy-Item "$runtime\$f" $homeDir -Force }
}

& "$PSScriptRoot\harmony.ps1" (Join-Path $homeDir "0Harmony.dll")

Copy-Item "$root\src\Legacy\bin\$cfg\net472\deSwitcher.Legacy.dll" $homeDir -Force

Copy-Item "$root\src\Compiler\bin\$cfg\net48\*" $comp -Recurse -Force
Remove-Item (Join-Path $comp "profile") -Recurse -Force -ErrorAction SilentlyContinue

Get-ChildItem $Out -Recurse -Filter *.pdb | Remove-Item -Force
[xml]$props = Get-Content -Raw "$root\Directory.Build.props"
$version = $props.Project.PropertyGroup.Version
foreach ($f in Get-ChildItem $homeDir -Recurse -File | Where-Object { $_.Name -like "deSwitcher*.dll" -or $_.Name -like "deSwitcher*.exe" }) {
    $v = [Reflection.AssemblyName]::GetAssemblyName($f.FullName).Version.ToString(3)
    if ($v -ne $version) { throw "$($f.Name) has version $v, expected $version. Nothing was packed." }
}
$homeRoot = (Resolve-Path $homeDir).Path.Length + 1
[IO.File]::WriteAllText((Join-Path $homeDir "version.txt"), $version)
$content = @(Get-ChildItem $homeDir -Recurse -File | ForEach-Object { $_.FullName.Substring($homeRoot).Replace("\", "/") }) + "content.txt" | Sort-Object
[IO.File]::WriteAllText((Join-Path $homeDir "content.txt"), ($content -join "`n") + "`n")

$pkg = Join-Path $root "out-workshop"
if (Test-Path $pkg) { Remove-Item $pkg -Recurse -Force }
$upd = Join-Path $pkg "deSwitcher"
New-Item -ItemType Directory -Force $upd | Out-Null
Copy-Item "$homeDir\*" $upd -Recurse -Force
$base = (Resolve-Path $upd).Path.Length + 1
$list = @("deSwitcher update $version")
foreach ($f in Get-ChildItem $upd -Recurse -File | Where-Object { $_.Name -ne "version.txt" } | Sort-Object FullName) {
    $list += (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + " " + $f.FullName.Substring($base).Replace("\", "/")
}
[IO.File]::WriteAllText((Join-Path $upd "files.txt"), ($list -join "`n") + "`n")

Write-Output "packed $version to $Out and $pkg"
