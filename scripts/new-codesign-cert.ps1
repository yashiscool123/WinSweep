param(
    [string]$OutPath = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutPath)) {
    $OutPath = Join-Path $root "signing\winsweep-codesign.pfx"
}
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $OutPath) | Out-Null
if (Test-Path $OutPath) { Remove-Item $OutPath -Force }

$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject "CN=WinSweep Self-Signed Code Signing" `
    -CertStoreLocation "Cert:\CurrentUser\My" -KeyExportPolicy Exportable `
    -KeyLength 2048 -HashAlgorithm SHA256 -NotAfter (Get-Date).AddYears(3)
$password = ConvertTo-SecureString "winsweep-local" -Force -AsPlainText
Export-PfxCertificate -Cert $cert -FilePath $OutPath -Password $password | Out-Null
Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)" -Force -ErrorAction SilentlyContinue
Write-Host "Created self-signed code-signing certificate: $OutPath"
