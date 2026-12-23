# Tests, builds and packs EdgeNap into dist\: the portable exe, the installer and their checksums.
#   .\build.ps1            everything
#   .\build.ps1 -SkipTests
param([switch]$SkipTests)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

function Invoke-Step([string]$Name, [scriptblock]$Action) {
    Write-Host "== $Name"
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Name failed" }
}

# Said now rather than after the tests.
if (Get-Process EdgeNap -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$PSScriptRoot\*" }) {
    throw 'EdgeNap is running from this folder. Quit it first, from its icon next to the clock.'
}

if (-not $SkipTests) { Invoke-Step 'Tests' { dotnet test tests/EdgeNap.Tests -nologo -v quiet } }
# From scratch: what WPF leaves from one build to the next ends up in the exe.
foreach ($folder in 'src\EdgeNap\obj\Release', 'src\EdgeNap\bin\Release') {
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
}
Invoke-Step 'App' { dotnet build src/EdgeNap -c Release -nologo -v quiet }

$exe = 'src\EdgeNap\bin\Release\net48\EdgeNap.exe'
$version = (Get-Item $exe).VersionInfo.FileVersion -replace '\.0$', ''
Invoke-Step 'Installer' { dotnet build installer -c Release -nologo -v quiet "-p:Version=$version" }

if (Test-Path dist) { Remove-Item dist\EdgeNap*.exe, dist\EdgeNap-*.msi }
New-Item -ItemType Directory -Force dist | Out-Null
Copy-Item $exe dist\EdgeNap.exe -Force
Get-ChildItem installer\bin -Recurse -Filter "EdgeNap-$version.msi" | Select-Object -First 1 | Copy-Item -Destination dist -Force
$sums = foreach ($name in 'EdgeNap.exe', "EdgeNap-$version.msi") {
    '{0}  {1}' -f (Get-FileHash "dist\$name" -Algorithm SHA256).Hash.ToLower(), $name
}
# Unix line ends, or sha256sum -c does not find the files.
[IO.File]::WriteAllText("$PSScriptRoot\dist\SHA256SUMS.txt", ($sums -join "`n") + "`n")
Get-ChildItem dist | Select-Object Name, Length | Format-Table -AutoSize
