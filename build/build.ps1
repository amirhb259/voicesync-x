<#
.SYNOPSIS
  Builds a complete VoiceSync X release: tests, app package, launcher, branded installer,
  signed update manifest and checksums.

.EXAMPLE
  ./build/build.ps1 -Version 1.0.0 -SigningKeyFile $HOME/.voicesyncx/update-signing-key.pem
  (CI passes the key through the UPDATE_SIGNING_KEY environment variable instead.)
#>
param(
    [string]$Version = "1.0.0",
    [string]$Configuration = "Release",
    [string]$Out = "out",
    [string]$PackageUrlBase = "",
    [string]$SigningKeyFile = "",
    [switch]$SkipTests
)
$ErrorActionPreference = "Stop"
if ($Version -notmatch '^\d{1,4}\.\d{1,4}\.\d{1,6}$') { throw "Version must look like 1.2.3 (got '$Version')." }
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
Set-Location $root
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"
if (-not $PackageUrlBase) { $PackageUrlBase = "https://github.com/amirhb259/voicesync-x/releases/download/v$Version" }

function Step($m) { Write-Host "`n==> $m" -ForegroundColor Cyan }
function Run([scriptblock]$b) { & $b; if ($LASTEXITCODE -ne 0) { throw "Command failed with exit code $LASTEXITCODE" } }

$outRoot = Join-Path $root $Out
if (Test-Path $outRoot) { Remove-Item -Recurse -Force $outRoot }
# Relative paths: MSBuild mis-parses property values that contain commas (e.g. in a parent folder name).
$appDir = "$Out/app"
$launcherDir = "$Out/launcher"
$payloadDir = "$Out/payload"
$setupDir = "$Out/setup"
$releaseDir = "$Out/release"
New-Item -ItemType Directory -Force $appDir, $launcherDir, $payloadDir, $setupDir, $releaseDir | Out-Null
$common = @("-c", $Configuration, "-r", "win-x64", "-p:Version=$Version", "-nologo")

if (-not $SkipTests) {
    Step "Unit tests"
    $env:VOICESYNCX_SKIP_MODEL_TESTS = "1"
    Run { dotnet test tests/VoiceSyncX.Tests -c $Configuration -nologo --logger "console;verbosity=minimal" }
    Remove-Item Env:VOICESYNCX_SKIP_MODEL_TESTS
}

Step "Publish launcher (trimmed single file)"
Run { dotnet publish src/VoiceSyncX.Launcher @common "-p:PublishDir=../../$Out/launcher/" }

Step "Publish application (self-contained)"
Run { dotnet publish src/VoiceSyncX.App @common --self-contained -p:PublishReadyToRun=true "-p:PublishDir=../../$Out/app/" }
# Native runtimes for other platforms are never loaded on Windows x64: drop them.
Get-ChildItem (Join-Path $appDir "runtimes") -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -notin @("win-x64", "vulkan") } | Remove-Item -Recurse -Force
Get-ChildItem (Join-Path $appDir "runtimes\vulkan") -Directory -ErrorAction SilentlyContinue |
    Where-Object { $_.Name -ne "win-x64" } | Remove-Item -Recurse -Force
Get-ChildItem $appDir -Filter *.pdb -Recurse | Remove-Item -Force
# Static import libraries (.lib) are only needed for linking native code, never at runtime.
Get-ChildItem $appDir -Filter *.lib -Recurse | Remove-Item -Force
# Licence texts of everything we redistribute (versions taken from the lock file / runtime config).
$licenses = Join-Path $appDir "licenses"
New-Item -ItemType Directory -Force $licenses | Out-Null
$pkgRoot = ((dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', '').Trim()
$lock = (Get-Content src/VoiceSyncX.Core/packages.lock.json -Raw | ConvertFrom-Json).dependencies.'net10.0-windows7.0'
$rc = Get-Content (Join-Path $appDir "VoiceSyncX.App.runtimeconfig.json") -Raw | ConvertFrom-Json
$rt = ($rc.runtimeOptions.includedFrameworks | Where-Object name -eq "Microsoft.NETCore.App").version
$desk = ($rc.runtimeOptions.includedFrameworks | Where-Object name -eq "Microsoft.WindowsDesktop.App").version
$copies = @{
    "onnxruntime-ThirdPartyNotices.txt" = "microsoft.ml.onnxruntime/$($lock.'Microsoft.ML.OnnxRuntime'.resolved)/ThirdPartyNotices.txt"
    "onnxruntime-LICENSE.txt"           = "microsoft.ml.onnxruntime/$($lock.'Microsoft.ML.OnnxRuntime'.resolved)/LICENSE"
    "whisper.net-LICENSE.txt"           = "whisper.net/$($lock.'Whisper.net'.resolved)/LICENSE"
    "dotnet-runtime-THIRD-PARTY-NOTICES.txt" = "microsoft.netcore.app.runtime.win-x64/$rt/THIRD-PARTY-NOTICES.TXT"
    "windowsdesktop-runtime-LICENSE.txt" = "microsoft.windowsdesktop.app.runtime.win-x64/$desk/LICENSE"
}
foreach ($name in $copies.Keys) {
    $src = Join-Path $pkgRoot $copies[$name]
    if (-not (Test-Path $src)) { throw "Licence file missing: $src" }
    Copy-Item $src (Join-Path $licenses $name)
}

$bundled = Join-Path $appDir "_launcher"
New-Item -ItemType Directory -Force $bundled | Out-Null
Copy-Item (Join-Path $launcherDir "VoiceSyncX.exe") $bundled

Step "Package"
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipName = "VoiceSyncX-$Version-win-x64.zip"
$zip = Join-Path (Resolve-Path $releaseDir) $zipName
[System.IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $appDir).Path, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
Copy-Item $zip (Join-Path $payloadDir "package.zip")
Copy-Item (Join-Path $launcherDir "VoiceSyncX.exe") $payloadDir
Set-Content -Path (Join-Path $payloadDir "version.txt") -Value $Version -NoNewline -Encoding ascii

Step "Build branded installer"
Run { dotnet publish src/VoiceSyncX.Setup @common "-p:PayloadDir=../../$Out/payload" "-p:PublishDir=../../$Out/setup/" }
$setupName = "VoiceSyncX-Setup-$Version.exe"
Copy-Item (Join-Path $setupDir "VoiceSyncX-Setup.exe") (Join-Path $releaseDir $setupName)
# Same bytes under a constant name: github.com/<repo>/releases/latest/download/VoiceSyncX-Setup.exe
# always serves the newest installer (used by the download button in the README).
Copy-Item (Join-Path $setupDir "VoiceSyncX-Setup.exe") (Join-Path $releaseDir "VoiceSyncX-Setup.exe")

Step "Update manifest"
Run { dotnet build tools/VoiceSyncX.ReleaseTool -c $Configuration -nologo -v q }
$tool = Get-ChildItem tools/VoiceSyncX.ReleaseTool/bin -Recurse -Filter vsx-release.exe | Where-Object { $_.FullName -match "\\$Configuration\\" } | Select-Object -First 1
$manifest = Join-Path $releaseDir "manifest.json"
Run { & $tool.FullName manifest --version $Version --package $zip --package-url "$PackageUrlBase/$zipName" `
        --setup (Join-Path $releaseDir $setupName) --setup-url "$PackageUrlBase/$setupName" `
        --notes-file CHANGELOG.md --notes-url "https://github.com/amirhb259/voicesync-x/releases/tag/v$Version" --out $manifest }

if ($SigningKeyFile -or $env:UPDATE_SIGNING_KEY) {
    Step "Sign manifest"
    $sig = Join-Path $releaseDir "manifest.json.sig"
    if ($SigningKeyFile) { Run { & $tool.FullName sign --manifest $manifest --key-file $SigningKeyFile --out $sig } }
    else { Run { & $tool.FullName sign --manifest $manifest --key-env UPDATE_SIGNING_KEY --out $sig } }
    Run { & $tool.FullName verify --manifest $manifest --sig $sig }
} else {
    Write-Warning "No signing key: manifest.json is NOT signed. Installed apps will refuse this update."
}

Step "Checksums"
$sums = Get-ChildItem $releaseDir -File | Where-Object Name -ne "SHA256SUMS.txt" | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
}
$sums | Set-Content (Join-Path $releaseDir "SHA256SUMS.txt") -Encoding ascii

Step "Done"
Get-ChildItem $releaseDir | Select-Object Name, @{ n = "MB"; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
