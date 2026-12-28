#!/bin/bash
# Puts the files that people download on the branch "download", where the links on the front page point.
#
#     tools/publish.sh BebrowSetup.exe Bebrow-linux.tar.gz
#
# The branch holds one commit, which each version replaces, so the repository does not grow by all old versions.
# It uses the account that git is signed in with. GitHub takes files up to 100 MB.
set -euo pipefail
[ $# -gt 0 ] || { sed -n '2,8s/^# \{0,1\}//p' "$0"; exit 1; }
root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/windows/Directory.Build.props")
[ -z "$(git -C "$root" status --porcelain)" ] || { echo "Commit your changes first, so that the files belong to a commit."; exit 1; }
git -C "$root" fetch -q origin main
[ "$(git -C "$root" rev-parse HEAD)" = "$(git -C "$root" rev-parse origin/main)" ] || { echo "Push main first."; exit 1; }
to=$(mktemp -d)
for f in "$@"; do
  [ "$(wc -c < "$f")" -lt 100000000 ] || { echo "$f is larger than GitHub takes. It belongs into a release."; exit 1; }
  cp "$f" "$to/"
done
cd "$to"
sha256sum -- * > SHA256SUMS.txt
cat > README.md <<END
# Bebrow $version

The files of the newest version. [The front page](https://github.com/aauusshh/BeBrow) says which one you need and how to install it.

The source code of this version is commit $(git -C "$root" rev-parse HEAD). Checksums are in [SHA256SUMS.txt](SHA256SUMS.txt).
END
git init -q -b download
git config user.name "$(git -C "$root" config user.name)"
git config user.email "$(git -C "$root" config user.email)"
git add .
git commit -q -m "Bebrow $version"
git push --force "$(git -C "$root" remote get-url origin)" download
echo "Bebrow $version is on the branch download:"; cat SHA256SUMS.txt
