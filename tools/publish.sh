#!/bin/bash
# Puts the files that people download on the branch "download", where the links on the front page point.
#
#     tools/publish.sh [--again] BeBrowSetup.exe BeBrow.mcpb BeBrow-linux.tar.gz
#
# The branch holds one commit, which each version replaces, so the repository does not grow by all old versions.
# A version that is there already stays as it is, unless you say --again.
# It uses the account that git is signed in with. GitHub takes files up to 100 MB.
set -euo pipefail
again=; [ "${1:-}" != --again ] || { again=1; shift; }
[ $# -gt 0 ] || { sed -n '2,9s/^# \{0,1\}//p' "$0"; exit 1; }
root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
here() { git -C "$root" "$@"; }
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/windows/Directory.Build.props")
[ -z "$(here status --porcelain --untracked-files=no)" ] || { echo "Commit your changes first, so that the files belong to a commit."; exit 1; }
[ -n "${GITHUB_ACTIONS:-}" ] || here fetch -q origin main
[ -n "${GITHUB_ACTIONS:-}" ] || [ "$(here rev-parse HEAD)" = "$(here rev-parse FETCH_HEAD)" ] || { echo "Push main first."; exit 1; }
if [ -z "$again" ] && here fetch -q origin download 2> /dev/null && [ "$(here show FETCH_HEAD:VERSION 2> /dev/null)" = "$version" ]; then
  echo "BeBrow $version is there already. Raise the version, or say --again."; exit 0
fi
to=$(mktemp -d)
for f in "$@"; do
  [ "$(wc -c < "$f")" -lt 100000000 ] || { echo "$f is larger than GitHub takes. It belongs into a release."; exit 1; }
  cp "$f" "$to/"
done
(cd "$to" && sha256sum -- * > SHA256SUMS.txt)
echo "$version" > "$to/VERSION"
cat > "$to/README.md" <<END
# BeBrow: the files

- **BeBrowSetup.exe** installs BeBrow on Windows, or puts the newest one over the one you have.
- **BeBrow.mcpb** connects the Claude app to BeBrow. BeBrow makes the same file for you under **Settings > Connected apps > Add to Claude**. [How it works](https://github.com/aauusshh/BeBrow/blob/main/docs/CONNECT.md)
- **BeBrow-linux.tar.gz** is BeBrow for Linux.

[The front page](https://github.com/aauusshh/BeBrow) says which one you need and how to install it.

They were made from commit $(here rev-parse HEAD). Checksums are in [SHA256SUMS.txt](SHA256SUMS.txt).
END
# A commit with nothing before it, made beside the files of the project.
export GIT_INDEX_FILE; GIT_INDEX_FILE=$(mktemp -u)
here --work-tree="$to" add --force "$to"
commit=$(here commit-tree -m "The files of BeBrow" "$(here write-tree)")
unset GIT_INDEX_FILE
here push --force origin "$commit:refs/heads/download"
echo "BeBrow $version is on the branch download:"; cat "$to/SHA256SUMS.txt"
