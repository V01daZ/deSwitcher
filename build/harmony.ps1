param([Parameter(Mandatory)][string]$File)
$ErrorActionPreference = "Stop"
$path = (Resolve-Path $File).Path
$source = "7b9e756306fa3d7620e02a857c8927a6ab04973f9bd8a77d3866700a6deac55c"
$sha = [Security.Cryptography.SHA256]::Create()
$bytes = [IO.File]::ReadAllBytes($path)
$hash = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace("-", "").ToLowerInvariant()
if ($hash -ne $source) { throw "0Harmony.dll is not the original Lib.Harmony 2.4.2 for net472: $hash" }
foreach ($change in @(0x62314, 0x32, 0x31), @(0x62332, 0x32, 0x31), @(0x62343, 0x2F, 0x30)) {
    if ($bytes[$change[0]] -ne $change[1]) { throw "0Harmony.dll has an unexpected byte at $($change[0])" }
    $bytes[$change[0]] = $change[2]
}
[IO.File]::WriteAllBytes($path, $bytes)
