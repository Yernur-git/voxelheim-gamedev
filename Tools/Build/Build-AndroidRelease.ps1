<#
  Voxelheim — signed release APK + AAB with the owner's upload key.

  Asks for the keystore password, passes it to one Unity batch build through environment variables of this
  process only, then removes it again (also from Unity's temporary Gradle project). The key and passwords never
  enter the repository or ProjectSettings. Close the Unity Editor first (one Unity per project).

  Run in PowerShell from the repository root:
    powershell -ExecutionPolicy Bypass -File Tools\Build\Build-AndroidRelease.ps1
  Output: Builds\Android\release\Voxelheim-<version>-<code>-release.apk / .aab (+ .sha256), log Logs\build-release.log
#>
param(
    [string]$Keystore = (Join-Path $env:USERPROFILE "VoxelheimKeys\voxelheim-upload.jks"),
    [string]$Alias = "voxelheim-upload",
    [string]$UnityEditor = "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor"
)
$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
if (-not (Test-Path $Keystore)) { throw "Keystore not found: $Keystore (create it with Tools\Build\New-UploadKeystore.ps1)" }
$unity = Join-Path $UnityEditor "Unity.exe"
$jdk = Join-Path $UnityEditor "Data\PlaybackEngines\AndroidPlayer\OpenJDK\bin"
$buildTools = Get-ChildItem (Join-Path $UnityEditor "Data\PlaybackEngines\AndroidPlayer\SDK\build-tools") | Sort-Object Name | Select-Object -Last 1
$log = Join-Path $repo "Logs\build-release.log"
New-Item -ItemType Directory -Force (Join-Path $repo "Logs") | Out-Null

$secure = Read-Host "Keystore password for $Alias" -AsSecureString
$bstr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)
try {
    $env:VOXELHEIM_KEYSTORE = (Resolve-Path $Keystore).Path
    $env:VOXELHEIM_KEY_ALIAS = $Alias
    $env:VOXELHEIM_KEYSTORE_PASS = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    $env:VOXELHEIM_KEY_PASS = $env:VOXELHEIM_KEYSTORE_PASS # PKCS12 keystores use one password for store and key
    Write-Host "Building (10-20 min)... log: $log" -ForegroundColor Cyan
    & $unity -batchmode -projectPath $repo -buildTarget Android `
        -executeMethod Voxelheim.EditorTools.VoxelheimBuild.BuildAndroidReleaseBatch -logFile $log | Out-Null
    $exit = $LASTEXITCODE
}
finally {
    [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
    foreach ($n in "VOXELHEIM_KEYSTORE", "VOXELHEIM_KEY_ALIAS", "VOXELHEIM_KEYSTORE_PASS", "VOXELHEIM_KEY_PASS") {
        [Environment]::SetEnvironmentVariable($n, $null, "Process")
    }
    # Unity writes the signing passwords into its temporary Gradle project (Library\Bee\Android); blank them there.
    Get-ChildItem (Join-Path $repo "Library\Bee\Android") -Recurse -Include *.gradle, *.properties, *.kts -ErrorAction SilentlyContinue |
        ForEach-Object {
            $text = Get-Content $_.FullName -Raw
            $clean = $text -replace '(?m)^(\s*(storePassword|keyPassword)\s*=?\s*)([''"]).*?\3', '$1$3$3'
            if ($clean -ne $text) { Set-Content $_.FullName $clean -NoNewline; Write-Host "scrubbed $($_.FullName)" }
        }
}

Select-String -Path $log -Pattern "VOXELHEIM_REPORT RELEASE" | ForEach-Object { $_.Line }
if ($exit -ne 0) { throw "Release build failed (exit $exit). See $log" }

$out = Join-Path $repo "Builds\Android\release"
foreach ($file in Get-ChildItem $out -Include *.apk, *.aab -Recurse | Sort-Object LastWriteTime -Descending | Select-Object -First 2) {
    if ($file.Extension -eq ".apk") {
        & (Join-Path $jdk "java.exe") -jar (Join-Path $buildTools.FullName "lib\apksigner.jar") verify --print-certs $file.FullName
    } else {
        & (Join-Path $jdk "jarsigner.exe") -verify $file.FullName
    }
    if ($LASTEXITCODE -ne 0) { throw "Signature check failed: $($file.FullName)" }
    $hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLower()
    "$hash *$($file.Name)" | Set-Content ($file.FullName + ".sha256") -Encoding ascii
    Write-Host "$($file.Name)  $([math]::Round($file.Length / 1MB, 1)) MB  SHA-256 $hash" -ForegroundColor Green
}
