param(
    [Parameter(Mandatory)][string]$Unsigned,
    [Parameter(Mandatory)][string]$Signed,
    [Parameter(Mandatory)][string]$Version,
    [Parameter(Mandatory)][string]$InstallUrl,
    [Parameter(Mandatory)][string]$CertificateThumbprint,
    [switch]$TestOnly
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$thumb = $CertificateThumbprint.Replace(' ', '').ToUpperInvariant()
if ($thumb -notmatch '^[0-9A-F]{40}$') { throw 'Invalid certificate thumbprint.' }
$cert = Get-Item "Cert:\CurrentUser\My\$thumb"
if (-not $cert.HasPrivateKey -or $cert.NotAfter -le (Get-Date) -or $cert.NotBefore -gt (Get-Date)) { throw 'Certificate/private key unavailable or expired. Sign in to SimplySign Desktop.' }
$eku = $cert.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.37' } | Select-Object -First 1
if (-not $eku -or '1.3.6.1.5.5.7.3.3' -notin @($eku.EnhancedKeyUsages | ForEach-Object { $_.Value })) { throw 'Certificate must have the code signing EKU.' }
if (Test-Path $Signed) { throw 'Choose a new, empty output directory.' }
$Unsigned = (Resolve-Path $Unsigned).Path
$Signed = [IO.Path]::GetFullPath($Signed)
if ($Signed.StartsWith("$Unsigned\", 'OrdinalIgnoreCase')) { throw 'Output must be outside the unsigned input.' }
python (Join-Path $PSScriptRoot 'clickonce_signing.py') hashes $Unsigned $Version $InstallUrl
Copy-Item -LiteralPath $Unsigned -Destination $Signed -Recurse
$command = Get-Command signtool.exe -ErrorAction SilentlyContinue
if ($command) { $signTool = $command.Source }
else {
    $bin = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $signTool = Get-ChildItem $bin -Recurse -Filter signtool.exe -File |
        Where-Object { $_.Directory.Name -eq 'x64' } |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (-not $signTool) { throw 'Install Windows SDK SignTool.' }
$temp = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
New-Item -ItemType Directory $temp | Out-Null
try {
    dotnet tool install --tool-path (Join-Path $temp 'tools') Microsoft.DotNet.Mage --version 10.0.0 --source https://api.nuget.org/v3/index.json
    $mage = Join-Path $temp 'tools\dotnet-mage.exe'
    $manifest = @(Get-ChildItem (Join-Path $Signed 'Application Files') -Recurse -Filter '*.manifest' -File)
    if ($manifest.Count -ne 1) { throw 'Expected one application manifest.' }
    $app = $manifest[0].FullName
    $deployment = Join-Path $Signed 'ForeverBar.Uploader.application'
    $signArgs = @('sign', '/sha1', $thumb, '/s', 'My', '/fd', 'SHA256')
    $mageArgs = @('-CertHash', $thumb)
    if (-not $TestOnly) {
        $signArgs += @('/tr', 'http://time.certum.pl', '/td', 'SHA256')
        $mageArgs += @('-TimestampUri', 'http://time.certum.pl')
    }
    foreach ($name in 'setup.exe','ForeverBar.Uploader.exe','ForeverBar.Uploader.dll','ForeverBar.Uploader.Core.dll') {
        if ($name -eq 'setup.exe') { $source = Join-Path $Signed $name }
        else {
            $matches = @(Get-ChildItem $manifest[0].Directory.FullName -Recurse -File | Where-Object { $_.Name -in @($name, "$name.deploy") })
            if ($matches.Count -ne 1) { throw "Expected one $name" }
            $source = $matches[0].FullName
        }
        $copy = Join-Path $temp $name
        Copy-Item -LiteralPath $source -Destination $copy
        & $signTool @signArgs $copy
        Copy-Item -LiteralPath $copy -Destination $source -Force
    }
    python (Join-Path $PSScriptRoot 'clickonce_signing.py') refresh $app
    & $mage -Sign $app @mageArgs
    python (Join-Path $PSScriptRoot 'clickonce_signing.py') refresh $deployment --app $app
    & $mage -Sign $deployment @mageArgs
    python (Join-Path $PSScriptRoot 'clickonce_signing.py') compare $Unsigned $Signed $Version $InstallUrl
    if (-not $TestOnly) {
        & (Join-Path $PSScriptRoot 'verify_signed_clickonce.ps1') -Directory $Signed -Version $Version -InstallUrl $InstallUrl -CertificateThumbprint $thumb
    } else {
        Write-Host 'TEST ONLY: temporary self-signed certificate, no timestamp, never deploy.'
    }
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force
}
