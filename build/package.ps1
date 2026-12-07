<#
.SYNOPSIS
  Publishes DTECH CAPTURE STUDIO and builds the release files:
    DTechCaptureStudio-<version>-win-x64.zip           (update package, used by the in-app updater)
    DTechCaptureStudio-<version>-setup-win-x64.exe     (per-user installer)
  When DTECH_RELEASE_SIGNING_KEY is set, also writes the signed release-manifest.json(.sig).
  When CODE_SIGNING_PFX_BASE64 and CODE_SIGNING_PFX_PASSWORD are set, Authenticode-signs the executables
  and the installer. Without them the files are unsigned and Windows SmartScreen will warn on first run.
.EXAMPLE
  ./build/package.ps1 -Version 1.0.0 -Channel Stable -Notes docs/release-notes.md
#>
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [ValidateSet('Stable', 'Beta', 'Development')][string]$Channel = 'Stable',
    [string]$Notes = '',
    [string]$OutDir = (Join-Path $PSScriptRoot '..' 'artifacts')
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$OutDir = [IO.Path]::GetFullPath($OutDir)
$publish = Join-Path $OutDir 'publish'
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
New-Item -ItemType Directory -Force -Path $OutDir, $publish | Out-Null

function Invoke-Checked([string]$File, [string[]]$Arguments) {
    & $File @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$File failed with exit code $LASTEXITCODE" }
}

Write-Host "Publishing app $Version"
Invoke-Checked dotnet @('publish', "$root/src/DTechCaptureStudio.App/DTechCaptureStudio.App.csproj", '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', "-p:Version=$Version", '-p:PublishDocumentationFiles=false', '-o', $publish)

# The update helper runs from a temp copy after the app has closed, so it must not depend on the app's files.
Write-Host 'Publishing standalone update helper'
Invoke-Checked dotnet @('publish', "$root/src/DTechCaptureStudio.UpdateHelper/DTechCaptureStudio.UpdateHelper.csproj", '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', '-p:PublishSingleFile=true', '-p:EnableCompressionInSingleFile=true', "-p:Version=$Version",
    '-p:PublishDocumentationFiles=false', '-p:DebugType=none', '-o', (Join-Path $publish 'updater'))

# Optional Authenticode signing. Only runs when the owner has added a real certificate as a secret.
$signtool = $null
if ($env:CODE_SIGNING_PFX_BASE64 -and $env:CODE_SIGNING_PFX_PASSWORD) {
    $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter signtool.exe |
        Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    if (-not $signtool) { throw 'signtool.exe not found' }
    $pfx = Join-Path ([IO.Path]::GetTempPath()) ("dtech-" + [guid]::NewGuid() + '.pfx')
    [IO.File]::WriteAllBytes($pfx, [Convert]::FromBase64String($env:CODE_SIGNING_PFX_BASE64))
}
function Sign-Files([string[]]$Files) {
    if (-not $signtool) { return }
    Invoke-Checked $signtool (@('sign', '/fd', 'SHA256', '/f', $pfx, '/p', $env:CODE_SIGNING_PFX_PASSWORD,
        '/tr', 'http://timestamp.digicert.com', '/td', 'SHA256') + $Files)
}

try {
    Sign-Files @((Join-Path $publish 'DTechCaptureStudio.exe'), (Join-Path $publish 'DTechCaptureStudio.dll'),
        (Join-Path $publish 'updater/DTechCaptureStudio.UpdateHelper.exe'))

    $zip = Join-Path $OutDir "DTechCaptureStudio-$Version-win-x64.zip"
    if (Test-Path $zip) { Remove-Item $zip -Force }
    Write-Host "Creating $zip"
    Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $zip -CompressionLevel Optimal

    $iscc = (Get-Command iscc.exe -ErrorAction SilentlyContinue)?.Source
    if (-not $iscc) { $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe' }
    if (-not (Test-Path $iscc)) {
        Write-Host 'Installing Inno Setup'
        Invoke-Checked choco @('install', 'innosetup', '-y', '--no-progress')
        $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    }
    Write-Host 'Building installer'
    $fileVersion = $Version.Split('-')[0]
    Invoke-Checked $iscc @("/DAppVersion=$Version", "/DFileVersion=$fileVersion", "/DSourceDir=$publish", "/DOutputDir=$OutDir", "$root/installer/DTechCaptureStudio.iss")
    Sign-Files @(Join-Path $OutDir "DTechCaptureStudio-$Version-setup-win-x64.exe")
}
finally {
    if ($signtool -and (Test-Path $pfx)) { Remove-Item $pfx -Force }
}

if ($env:DTECH_RELEASE_SIGNING_KEY) {
    Write-Host 'Signing release manifest'
    $toolArgs = @('run', '--project', "$root/tools/DTechCaptureStudio.ReleaseTool", '-c', 'Release', '--', 'sign',
        '--package', $zip, '--version', $Version, '--channel', $Channel, '--out', $OutDir)
    if ($Notes) { $toolArgs += @('--notes', $Notes) }
    Invoke-Checked dotnet $toolArgs
} else {
    Write-Host 'DTECH_RELEASE_SIGNING_KEY not set: no signed manifest, so the in-app updater will not offer this build.'
}

Get-ChildItem $OutDir -File | Format-Table Name, Length
