param(
    [string]$OutputDirectory = 'artifacts/clickonce',
    [string]$InstallUrl = 'https://example.invalid/foreverbar-uploader/'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$uri = [Uri]$InstallUrl
if (-not $uri.IsAbsoluteUri -or $uri.Scheme -ne 'https' -or
    -not $InstallUrl.EndsWith('/') -or $uri.Query -or $uri.Fragment -or $uri.UserInfo) {
    throw 'InstallUrl must be an absolute HTTPS directory URL ending in / without credentials, query or fragment.'
}
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid release version.' }

$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
if (-not (Test-Path $vswhere)) { throw 'Install Visual Studio with the .NET desktop development workload.' }
$install = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -property installationPath | Select-Object -First 1
if (-not $install) { throw 'Visual Studio MSBuild not found.' }
$msbuild = Join-Path $install 'MSBuild\Current\Bin\amd64\MSBuild.exe'
if (-not (Test-Path $msbuild)) { throw 'Visual Studio x64 MSBuild not found.' }
$project = Join-Path $root 'ForeverBar.Uploader\ForeverBar.Uploader.csproj'
$profile = Join-Path $root 'ForeverBar.Uploader\Properties\PublishProfiles\ClickOnce.pubxml'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if ((Test-Path $out) -and @(Get-ChildItem -Force $out).Count -gt 0) {
    throw 'The target directory must be empty; old deployment files must not be mixed into a candidate.'
}
New-Item -ItemType Directory -Force -Path $out | Out-Null
$publish = $out.Replace('\', '/') + '/'
$msbuildArgs = @(
    $project, '/restore', '/t:Publish', '/p:Configuration=Release',
    "/p:PublishProfile=$profile", "/p:PublishDir=$publish", "/p:PublishUrl=$publish",
    "/p:ApplicationVersion=$version.0", "/p:ClickOnceInstallUrl=$InstallUrl",
    '/p:ContinuousIntegrationBuild=true', '/p:SignManifests=false',
    '/p:DebugType=none', '/p:DebugSymbols=false', '/verbosity:minimal'
)
& $msbuild @msbuildArgs
if ($LASTEXITCODE -ne 0) { throw 'ClickOnce publish failed.' }

python (Join-Path $PSScriptRoot 'verify_clickonce.py') $out "$version.0" $InstallUrl
if ($LASTEXITCODE -ne 0) { throw 'ClickOnce verification failed.' }
Write-Host "Unsigned ClickOnce candidate verified: $out"
