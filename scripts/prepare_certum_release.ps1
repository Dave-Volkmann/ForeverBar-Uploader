param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+$')][string]$RunId,
    [Parameter(Mandatory)][string]$CertificateThumbprint,
    [switch]$Submit
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = 'Dave-Volkmann/ForeverBar-Uploader'
$url = 'https://azeroth-forever.net/clickonce/foreverbar-uploader/'
Push-Location (Join-Path $PSScriptRoot '..')
try {
    if (git status --porcelain) { throw 'Use a clean checkout of main.' }
    $sha = git rev-parse HEAD
    $main = gh api "repos/$repo/git/ref/heads/main" --jq .object.sha
    $run = gh api "repos/$repo/actions/runs/$RunId" | ConvertFrom-Json
    if ($sha -ne $main -or $run.head_sha -ne $sha -or $run.head_branch -ne 'main' -or
        $run.event -ne 'workflow_dispatch' -or $run.conclusion -ne 'success' -or
        $run.path -notmatch '^\.github/workflows/prepare-release\.yml(?:@refs/heads/main)?$') {
        throw 'Use the successful unsigned release-build run for the current main checkout.'
    }
    $version = ([xml](Get-Content 'Directory.Build.props' -Raw)).Project.PropertyGroup.Version
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Invalid project version.' }
    $work = Join-Path ([IO.Path]::GetTempPath()) ("ForeverBar-$version-$RunId-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory $work | Out-Null
    $unsigned = Join-Path $work 'unsigned'
    $signed = Join-Path $work 'signed'
    gh run download $RunId --repo $repo --name "ClickOnce-Webserver-unsigned-v$version" --dir $unsigned
    & (Join-Path $PSScriptRoot 'sign_clickonce.ps1') -Unsigned $unsigned -Signed $signed -Version "$version.0" -InstallUrl $url -CertificateThumbprint $CertificateThumbprint
    $assetName = "certum-signed-v$version-$RunId.zip"
    $archive = Join-Path $work $assetName
    python -c "import shutil,sys; shutil.make_archive(sys.argv[1][:-4], 'zip', sys.argv[2])" $archive $signed
    Write-Host "Verified signed archive: $archive"
    if (-not $Submit) {
        Write-Host 'Local signing only. No GitHub draft or deployment started.'
        return
    }
    $tag = "certum-staging-v$version-$RunId"
    $title = "[STAGING - DO NOT PUBLISH] $tag"
    $main = gh api "repos/$repo/git/ref/heads/main" --jq .object.sha
    if ($main -ne $sha) { throw 'main changed; start a new build.' }
    gh release create $tag $archive --repo $repo --target $sha --draft --prerelease --title $title --notes 'Temporary private draft for signed build verification. Do not publish this draft or its ZIP.'
    $filter = '.[] | select(.tag_name == "{0}")' -f $tag
    $stages = @(gh api --paginate "repos/$repo/releases?per_page=100" --jq $filter | ForEach-Object { $_ | ConvertFrom-Json })
    if ($stages.Count -ne 1 -or -not $stages[0].draft -or $stages[0].assets.Count -ne 1 -or $stages[0].assets[0].name -ne $assetName) { throw 'Unexpected staging draft; inspect manually.' }
    gh workflow run publish-certum.yml --repo $repo --ref main -f "build_run_id=$RunId" -f "staging_release_id=$($stages[0].id)" -f "signed_asset_id=$($stages[0].assets[0].id)"
    Write-Host 'Verification/deployment workflow requested. Review Actions and publish only the final Setup-only draft.'
} finally { Pop-Location }
