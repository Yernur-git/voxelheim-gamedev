<#
  Voxelheim — creates the Google Play UPLOAD key, once, on the owner's machine.

  The keystore stays OUTSIDE the repository (default: %USERPROFILE%\VoxelheimKeys\voxelheim-upload.jks).
  keytool asks for the password (twice) and for the certificate name fields; nothing is stored by this script.
  Keep the .jks file and its password in a password manager and a second backup: without them you cannot
  publish updates under this upload key (with Play App Signing Google can reset a lost upload key, slowly).

  Run in PowerShell from the repository root:
    powershell -ExecutionPolicy Bypass -File Tools\Build\New-UploadKeystore.ps1
#>
param(
    [string]$Keystore = (Join-Path $env:USERPROFILE "VoxelheimKeys\voxelheim-upload.jks"),
    [string]$Alias = "voxelheim-upload",
    [string]$UnityEditor = "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor"
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$full = [IO.Path]::GetFullPath($Keystore)
if ($full.StartsWith($repo, [StringComparison]::OrdinalIgnoreCase)) { throw "Keep the keystore outside the repository: $full" }
if (Test-Path $full) { throw "A keystore already exists at $full. Never overwrite an upload key." }
New-Item -ItemType Directory -Force (Split-Path $full) | Out-Null

$keytool = Join-Path $UnityEditor "Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin\keytool.exe"
if (-not (Test-Path $keytool)) { throw "keytool not found: $keytool (pass -UnityEditor <path to the Editor folder>)" }

Write-Host "Creating $full (alias $Alias). keytool will ask for a password and your name / organisation." -ForegroundColor Cyan
& $keytool -genkeypair -v -storetype PKCS12 -keystore $full -alias $Alias -keyalg RSA -keysize 2048 -validity 10000
if ($LASTEXITCODE -ne 0) { throw "keytool failed (exit $LASTEXITCODE)" }
Write-Host "Done. Back up $full and its password now. Next: Tools\Build\Build-AndroidRelease.ps1" -ForegroundColor Green
