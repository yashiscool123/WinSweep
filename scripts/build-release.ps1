param(
    [string]$InnoSetupPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Version comes from the app project. AppPaths.VersionLabel must match it.
$csprojPath = Join-Path $root "src\WinSweep.App\WinSweep.App.csproj"
$csprojText = Get-Content -LiteralPath $csprojPath -Raw
if ($csprojText -notmatch "<Version>([^<]+)</Version>") {
    throw "Could not read <Version> from $csprojPath"
}
$version = $Matches[1].Trim()

$appPathsPath = Join-Path $root "src\WinSweep.Core\Utilities\AppPaths.cs"
$appPathsText = Get-Content -LiteralPath $appPathsPath -Raw
if ($appPathsText -notmatch 'VersionLabel\s*=\s*"([^"]+)"') {
    throw "Could not read VersionLabel from $appPathsPath"
}
$label = $Matches[1].Trim()
if ($label -ne $version) {
    throw "Version mismatch: csproj Version is '$version' but AppPaths.VersionLabel is '$label'."
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw ".NET SDK was not found. Install the .NET 11 SDK."
}

$iscc = $InnoSetupPath
if ([string]::IsNullOrWhiteSpace($iscc)) {
    $candidates = @(
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe")
    )
    $iscc = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (-not $iscc) {
        $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($cmd) { $iscc = $cmd.Source }
    }
}
if (-not $iscc -or -not (Test-Path -LiteralPath $iscc)) {
    throw "ISCC.exe (Inno Setup 6) was not found. Install Inno Setup 6 or pass -InnoSetupPath."
}

Write-Host "== Build (Release) =="
& $dotnet.Source build WinSweep.sln -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed." }

Write-Host "== Self-tests =="
$selfTest = Join-Path $root "tests\WinSweep.SelfTest\bin\Release\net11.0-windows\WinSweep.SelfTest.exe"
if (-not (Test-Path -LiteralPath $selfTest)) {
    throw "Self-test runner was not found: $selfTest"
}
& $selfTest
if ($LASTEXITCODE -ne 0) { throw "Self-tests failed." }

Write-Host "== Publish (win-x64, self-contained, single file, uncompressed) =="
$buildDir = Join-Path $root "build"
$publishDir = Join-Path $buildDir "publish"
if (Test-Path -LiteralPath $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $publishDir | Out-Null

$publishArgs = @(
    "publish", (Join-Path $root "src\WinSweep.App\WinSweep.App.csproj"),
    "-c", "Release",
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=false",
    "-p:DebugType=none",
    "-o", $publishDir,
    "--nologo"
)
& $dotnet.Source @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

$publishedExe = Join-Path $publishDir "WinSweep.exe"
$publishedRules = Join-Path $publishDir "rules"
if (-not (Test-Path -LiteralPath $publishedExe)) { throw "Published app was not found: $publishedExe" }
foreach ($ruleFile in @("cleanup-rules.tsv", "registry-rules.tsv", "browser-rules.tsv", "leftover-rules.tsv", "installer-aliases.tsv", "ai-keywords.txt")) {
    if (-not (Test-Path -LiteralPath (Join-Path $publishedRules $ruleFile))) {
        throw "Published rule file was not found: $ruleFile in $publishedRules"
    }
}

Write-Host "== Compact rules =="
& $selfTest --compact-rules $publishedRules
if ($LASTEXITCODE -ne 0) { throw "Rule compaction failed." }

# dist\WinSweep.exe + dist\rules stay as the direct-run app.
$distDir = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $distDir | Out-Null
$distExe = Join-Path $distDir "WinSweep.exe"
$distRules = Join-Path $distDir "rules"
Copy-Item -LiteralPath $publishedExe -Destination $distExe -Force
if (Test-Path -LiteralPath $distRules) {
    Remove-Item -LiteralPath $distRules -Recurse -Force
}
Copy-Item -LiteralPath $publishedRules -Destination $distRules -Recurse -Force

# Sign the direct-run exe before the portable ZIP and the installer pick it up.
Write-Host "== Sign app =="
& (Join-Path $PSScriptRoot "sign.ps1") -Path $distExe
if ($LASTEXITCODE -ne 0) { throw "App signing failed." }

Write-Host "== Portable ZIP =="
$portableRoot = Join-Path $buildDir "portable"
$portableDir = Join-Path $portableRoot "WinSweep-Portable-$version"
if (Test-Path -LiteralPath $portableRoot) {
    Remove-Item -LiteralPath $portableRoot -Recurse -Force
}
New-Item -ItemType Directory -Force -Path $portableDir | Out-Null
Copy-Item -LiteralPath $distExe -Destination (Join-Path $portableDir "WinSweep.exe") -Force
Copy-Item -LiteralPath $distRules -Destination (Join-Path $portableDir "rules") -Recurse -Force

$zipPath = Join-Path $distDir "WinSweep-Portable-$version.zip"
if (Test-Path -LiteralPath $zipPath) {
    Remove-Item -LiteralPath $zipPath -Force
}
$zip = [System.IO.Compression.ZipFile]::Open($zipPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    Get-ChildItem -LiteralPath $portableRoot -Recurse -File | ForEach-Object {
        $entryName = $_.FullName.Substring($portableRoot.Length).TrimStart('\', '/').Replace('\', '/')
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip,
            $_.FullName,
            $entryName,
            [System.IO.Compression.CompressionLevel]::Optimal
        ) | Out-Null
    }
}
finally {
    $zip.Dispose()
}
if (-not (Test-Path -LiteralPath $zipPath)) { throw "Portable ZIP was not created: $zipPath" }

Write-Host "== Installer (Inno Setup 6) =="
& $iscc "/DMyAppVersion=$version" (Join-Path $root "installer\winsweep.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compile failed." }

$setupPath = Join-Path $distDir "WinSweep-Setup-$version.exe"
if (-not (Test-Path -LiteralPath $setupPath)) {
    throw "Expected installer was not created: $setupPath"
}

Write-Host "== Sign installer =="
& (Join-Path $PSScriptRoot "sign.ps1") -Path $setupPath
if ($LASTEXITCODE -ne 0) { throw "Installer signing failed." }

Write-Host "== SHA-256 checksums =="
$checksumPath = Join-Path $distDir "SHA256SUMS.txt"
$checksumLines = foreach ($file in @($distExe, $zipPath, $setupPath)) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $(Split-Path -Leaf $file)"
}
[System.IO.File]::WriteAllText($checksumPath, (($checksumLines -join "`n") + "`n"), [System.Text.Encoding]::ASCII)
if (-not (Test-Path -LiteralPath $checksumPath)) {
    throw "Checksum file was not created: $checksumPath"
}

Write-Host "== Release files =="
foreach ($file in @($distExe, $zipPath, $setupPath, $checksumPath)) {
    $info = Get-Item -LiteralPath $file
    Write-Host ("{0}  ({1:N1} MB)" -f $info.FullName, ($info.Length / 1MB))
}
