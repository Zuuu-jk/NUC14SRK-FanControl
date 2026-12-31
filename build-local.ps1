# Run in an x64 Developer PowerShell for Visual Studio. No elevation needed.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
New-Item -Path 'build','package' -ItemType Directory -Force | Out-Null
rc.exe /nologo /fo build\NucFan.res native\NucFan.rc
if ($LASTEXITCODE -ne 0) {throw 'Service resources failed'}
cl.exe /nologo /std:c++17 /utf-8 /O2 /W4 /MT /EHsc /guard:cf /Fo:build\NucFan.obj /Fe:package\NucFan.exe native\NucFan.cpp build\NucFan.res /link /DYNAMICBASE /NXCOMPAT /CETCOMPAT /GUARD:CF /SUBSYSTEM:WINDOWS /DEPENDENTLOADFLAG:0x800
if ($LASTEXITCODE -ne 0) {throw 'Native component build failed'}
cl.exe /nologo /std:c++17 /utf-8 /O2 /W4 /MT /EHsc /Fo:build\Tests.obj /Fe:build\Tests.exe native\Tests.cpp /link /SUBSYSTEM:CONSOLE
if ($LASTEXITCODE -ne 0) {throw 'Test build failed'}
.\build\Tests.exe
if ($LASTEXITCODE -ne 0) {throw 'Simulated fan tests failed'}
$hash=(Get-FileHash -LiteralPath 'package\NucFan.exe' -Algorithm SHA256).Hash
$src=(Resolve-Path 'nuc\NucFanClient.cs').Path
$before=[IO.File]::ReadAllText($src)
try {
    $after=$before -replace 'const string ServiceHash = "[A-F0-9]{64}";', ('const string ServiceHash = "'+$hash+'";')
    if (-not $after.Contains($hash)) {throw 'Cannot pin rebuilt installer hash'}
    [IO.File]::WriteAllText($src,$after,[Text.UTF8Encoding]::new($false))
    dotnet publish nuc/NUC14SRK-FanControl.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:UseSharedCompilation=false -p:DebugType=None -p:DebugSymbols=false -o build/publish
    if ($LASTEXITCODE -ne 0) {throw 'Panel build failed'}
    Copy-Item -LiteralPath 'build\publish\NUC14SRK-FanControl.exe' -Destination 'package\NUC14SRK-FanControl.exe' -Force
    Copy-Item -LiteralPath 'LICENSE' -Destination 'package\LICENSE.txt' -Force
    Get-FileHash -LiteralPath 'package\NUC14SRK-FanControl.exe','package\NucFan.exe'
} finally {
    [IO.File]::WriteAllText($src,$before,[Text.UTF8Encoding]::new($false))
}
