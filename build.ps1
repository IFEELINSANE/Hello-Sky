# Run from a Windows x64 machine with .NET 10 SDK. No administrator privileges needed.
[CmdletBinding()]
param([switch]$Test)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Push-Location $PSScriptRoot
try {
    if ([Environment]::OSVersion.Platform -ne 'Win32NT') { throw 'Hello Sky targets Windows.' }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first.' }
    if (-not (dotnet --list-sdks | Select-String '^10\.')) { throw 'The .NET 10 SDK is required.' }
    Expand-Archive -LiteralPath '.\assets\Interface.zip' -DestinationPath '.\assets' -Force
    $output = Join-Path $PSScriptRoot 'app'
    foreach ($name in 'Spatial','Service','Control','Cli') {
        $project = "src\Itachi.$name\Itachi.$name.csproj"
        dotnet publish $project -c Release -r win-x64 --self-contained false -o $output
        if ($LASTEXITCODE -ne 0) { throw "Build failed for $name" }
    }
    foreach ($program in 'HelloSky','HelloSkyCore','HelloSkySettings','sky-cli') {
        if (-not (Test-Path -LiteralPath (Join-Path $output "$program.exe"))) { throw "$program.exe is missing." }
    }
    if ($Test) {
        dotnet run --project tests\WorkerCheck\WorkerCheck.csproj -c Release -r win-x64
        if ($LASTEXITCODE -ne 0) { throw 'Worker checks failed.' }
    }
    Write-Host 'Build complete. Run Hello Sky.bat to open the desktop panel.'
} finally {
    Pop-Location
}
