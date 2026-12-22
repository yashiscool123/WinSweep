param(
    [Parameter(Mandatory = $true)]
    [string[]]$Path,
    [string]$CertPath = $env:WINSWEEP_SIGN_CERT,
    [string]$CertPassword = $env:WINSWEEP_CERT_PASSWORD,
    [string]$TimestampUrl = "http://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($CertPath)) {
    $localCert = Join-Path $root "signing\winsweep-codesign.pfx"
    if (Test-Path -LiteralPath $localCert) {
        $CertPath = $localCert
        if ([string]::IsNullOrWhiteSpace($CertPassword)) { $CertPassword = "winsweep-local" }
    }
}
if ([string]::IsNullOrWhiteSpace($CertPath) -or -not (Test-Path -LiteralPath $CertPath)) {
    Write-Error "A code-signing certificate (.pfx) is required. Set WINSWEEP_SIGN_CERT (and WINSWEEP_CERT_PASSWORD) or run scripts\new-codesign-cert.ps1."
    exit 1
}
$files = @()
foreach ($item in $Path) {
    if (Test-Path -LiteralPath $item -PathType Container) {
        $files += Get-ChildItem -LiteralPath $item -File | Where-Object { $_.Extension -in ".exe", ".dll", ".msi" } | ForEach-Object { $_.FullName }
    } elseif (Test-Path -LiteralPath $item) {
        $files += (Resolve-Path -LiteralPath $item).Path
    } else {
        Write-Error "File not found: $item"
        exit 1
    }
}

$signtool = $null
$cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
if ($cmd) { $signtool = $cmd.Source }
if (-not $signtool) {
    $kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
    if (Test-Path -LiteralPath $kits) {
        $signtool = Get-ChildItem -LiteralPath $kits -Recurse -Filter signtool.exe -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match "x64" } | Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
    }
}

if ($signtool) {
    foreach ($file in $files) {
        Write-Host "Signing with signtool: $file"
        $signArgs = @("sign", "/fd", "SHA256", "/f", $CertPath)
        if ($CertPassword) { $signArgs += @("/p", $CertPassword) }
        $signArgs += @("/tr", $TimestampUrl, "/td", "SHA256", $file)
        & $signtool @signArgs
        if ($LASTEXITCODE -ne 0) { Write-Error "signtool failed for $file"; exit 1 }
    }
} else {
    Write-Host "signtool.exe was not found. Using PowerShell Set-AuthenticodeSignature."
    try {
        $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2($CertPath, $CertPassword)
    } catch {
        Write-Error "Could not open the certificate. Check WINSWEEP_CERT_PASSWORD or the pfx password. $($_.Exception.Message)"
        exit 1
    }
    $failed = $false
    foreach ($file in $files) {
        Write-Host "Signing: $file"
        # No timestamp server here: offline builds cannot reach it reliably.
        $result = Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256
        if (-not $result.SignerCertificate) {
            Write-Host "Status: $($result.Status) $($result.StatusMessage)"
            $failed = $true
        } elseif ($result.Status -ne "Valid") {
            # A self-signed certificate gives UntrustedRoot/UnknownError even when the signature is valid.
            Write-Warning "Signature present but not trusted on this PC ($($result.Status)). Install the certificate as trusted or use a trusted certificate for public releases."
            Write-Host "Status: $($result.Status) $($result.StatusMessage)"
        } else {
            Write-Host "Status: $($result.Status)"
        }
    }
    if ($failed) { Write-Error "One or more files were not signed."; exit 1 }
}
Write-Host "Signing complete for $($files.Count) file(s)."
