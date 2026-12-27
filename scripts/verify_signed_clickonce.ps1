param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$InstallUrl,
    [Parameter(Mandatory)][string]$CertificateThumbprint
)
$ErrorActionPreference = 'Stop'
$thumbprint = $CertificateThumbprint.Replace(' ', '').ToUpperInvariant()
if ($thumbprint -notmatch '^[0-9A-F]{40}$') { throw 'Configure the approved signing certificate thumbprint.' }
$directory = (Resolve-Path $Directory).Path
python (Join-Path $PSScriptRoot 'verify_clickonce.py') $directory $Version $InstallUrl
if ($LASTEXITCODE -ne 0) { throw 'Signed deployment structure is invalid.' }

# Use the installed Windows SDK manifest verifier; verify both XML signatures.
$mage = Get-Command mage.exe -ErrorAction SilentlyContinue
if ($mage) { $magePath = $mage.Source }
else {
    $sdk = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft SDKs\Windows\v10.0A\bin'
    $magePath = Get-ChildItem $sdk -Filter mage.exe -Recurse -File |
        Where-Object { $_.FullName -match 'NETFX 4\.[78]' } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $magePath) { throw 'Windows SDK manifest verifier (mage.exe) unavailable.' }
$manifest = Join-Path $directory 'ForeverBar.Uploader.application'
$application = @(Get-ChildItem (Join-Path $directory 'Application Files') -Filter '*.manifest' -Recurse -File)
if ($application.Count -ne 1) { throw 'Expected one application manifest.' }
foreach ($path in @($manifest, $application[0].FullName)) {
    & $magePath -Verify $path
    if ($LASTEXITCODE -ne 0) { throw "Manifest signature verification failed: $path" }
    $xml = [xml](Get-Content $path -Raw)
    $found = $false
    foreach ($node in $xml.SelectNodes("//*[local-name()='Signature']//*[local-name()='X509Certificate']")) {
        $cert = [Security.Cryptography.X509Certificates.X509Certificate2]::new([Convert]::FromBase64String($node.InnerText))
        if ($cert.Thumbprint -eq $thumbprint) { $found = $true }
        $cert.Dispose()
    }
    if (-not $found) { throw "Approved signing certificate not found in manifest: $path" }
    if (-not $xml.SelectSingleNode("//*[local-name()='Signature']//*[local-name()='Timestamp']")) { throw "Missing manifest timestamp: $path" }
}
$temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
New-Item -ItemType Directory $temp | Out-Null
try {
    $files = @('setup.exe', 'ForeverBar.Uploader.exe', 'ForeverBar.Uploader.dll', 'ForeverBar.Uploader.Core.dll')
    foreach ($name in $files) {
        if ($name -eq 'setup.exe') { $source = Join-Path $directory $name }
        else {
            $matches = @(Get-ChildItem $application[0].Directory.FullName -Recurse -File |
                Where-Object { $_.Name -in @($name, "$name.deploy") })
            if ($matches.Count -ne 1) { throw "Expected one signed $name" }
            $source = $matches[0].FullName
        }
        $copy = Join-Path $temp $name
        Copy-Item -LiteralPath $source -Destination $copy
        $signature = Get-AuthenticodeSignature -LiteralPath $copy
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $thumbprint) {
            throw "Unexpected or invalid Authenticode signature: $name"
        }
        if (-not $signature.TimeStamperCertificate) { throw "Missing trusted timestamp: $name" }
    }
} finally { Remove-Item -LiteralPath $temp -Recurse -Force }
Write-Host 'Signed installer, first-party binaries and manifests verified.'
