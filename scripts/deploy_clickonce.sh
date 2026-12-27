#!/usr/bin/env bash
# Called only by the protected production job after SignPath and Windows verification.
set -euo pipefail

directory="$1"
version="$2"
root='/home/www/STRATO-apps/drupal_01/app/clickonce/foreverbar-uploader'
[[ "$version" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]]
[[ "$GITHUB_RUN_ID" =~ ^[0-9]+$ && "$GITHUB_RUN_ATTEMPT" =~ ^[0-9]+$ ]]
[[ "$STRATO_HOST" =~ ^[a-zA-Z0-9][a-zA-Z0-9.-]+$ ]]
[[ "$STRATO_USER" =~ ^[a-zA-Z0-9][a-zA-Z0-9_-]+$ ]]
test -n "$STRATO_SSH_KEY"
test -n "$STRATO_KNOWN_HOSTS"
install -m 700 -d "$HOME/.ssh"
printf '%s\n' "$STRATO_SSH_KEY" > "$HOME/.ssh/clickonce_deploy"
printf '%s\n' "$STRATO_KNOWN_HOSTS" > "$HOME/.ssh/clickonce_known_hosts"
chmod 600 "$HOME/.ssh/clickonce_deploy" "$HOME/.ssh/clickonce_known_hosts"
target="$STRATO_USER@$STRATO_HOST"
ssh_options=(-p 22 -i "$HOME/.ssh/clickonce_deploy" -o IdentitiesOnly=yes -o BatchMode=yes -o StrictHostKeyChecking=yes -o "UserKnownHostsFile=$HOME/.ssh/clickonce_known_hosts")
rsync_ssh="ssh -p 22 -i $HOME/.ssh/clickonce_deploy -o IdentitiesOnly=yes -o BatchMode=yes -o StrictHostKeyChecking=yes -o UserKnownHostsFile=$HOME/.ssh/clickonce_known_hosts"
incoming=".incoming-$GITHUB_RUN_ID-$GITHUB_RUN_ATTEMPT"
version_dir="ForeverBar.Uploader_$(tr . _ <<< "$version")_0"
test -d "$directory/Application Files/$version_dir"
test -f "$directory/setup.exe"
test -f "$directory/ForeverBar.Uploader.application"
# The current manifest must not be overwritten by the same or an older version.
ssh "${ssh_options[@]}" "$target" "if test -f '$root/ForeverBar.Uploader.application'; then test -s '$root/ForeverBar.Uploader.application' && cat '$root/ForeverBar.Uploader.application'; fi" > previous.application
python3 scripts/clickonce_release.py previous previous.application "$version.0"
# Create a distinct staging directory, never delete or overwrite another release.
ssh "${ssh_options[@]}" "$target" "sh -s -- '$root' '$incoming' '$version_dir'" <<'REMOTE'
set -eu
root=$1
incoming=$2
version_dir=$3
test -d /home/www/STRATO-apps/drupal_01/app
mkdir -p "$root/Application Files"
test ! -e "$root/Application Files/$version_dir"
mkdir "$root/$incoming"
REMOTE
rsync -r --checksum -e "$rsync_ssh" "$directory/" "$target:$root/$incoming/"
rsync -e "$rsync_ssh" scripts/clickonce.htaccess "$target:$root/$incoming/hosting.htaccess"

# Install static content types without replacing an existing different configuration.
# Move only the new immutable version folder into its final location.
ssh "${ssh_options[@]}" "$target" "sh -s -- '$root' '$incoming' '$version_dir'" <<'REMOTE'
set -eu
root=$1
incoming=$2
version_dir=$3
cd "$root"
if test -e .htaccess; then
    cmp .htaccess "$incoming/hosting.htaccess"
else
    mv "$incoming/hosting.htaccess" .htaccess
fi
test ! -e "Application Files/$version_dir"
mv "$incoming/Application Files/$version_dir" "Application Files/$version_dir"
REMOTE
# Verify each referenced application payload over HTTPS BEFORE activating the new manifest.
python3 scripts/clickonce_release.py hosted "$directory" "$version" payload

# Keep backups until the complete public deployment has been checked.
# Manifest is the switch: replace it atomically, after all versioned files and setup.exe.
ssh "${ssh_options[@]}" "$target" "sh -s -- '$root' '$incoming'" <<'REMOTE'
set -eu
root=$1
incoming=$2
cd "$root"
for file in setup.exe ForeverBar.Uploader.application; do
    if test -f "$file"; then cp -p "$file" "$incoming/previous-$file"; fi
done
mv "$incoming/setup.exe" setup.exe
mv "$incoming/ForeverBar.Uploader.application" ForeverBar.Uploader.application
REMOTE
if ! python3 scripts/clickonce_release.py hosted "$directory" "$version" all; then
    echo "::error::Public verification failed; restoring prior entry files (new version payload retained)."
    ssh "${ssh_options[@]}" "$target" "sh -s -- '$root' '$incoming'" <<'REMOTE'
set -eu
root=$1
incoming=$2
cd "$root"
for file in ForeverBar.Uploader.application setup.exe; do
    if test -f "$incoming/previous-$file"; then
        mv "$incoming/previous-$file" "$file"
    else
        rm -f "$file"
    fi
done
REMOTE
    exit 1
fi
# Only remove this run's known staging directory, not any current or past version.
ssh "${ssh_options[@]}" "$target" "rm -rf -- '$root/$incoming'"
echo "Verified signed ClickOnce deployment $version is active."
