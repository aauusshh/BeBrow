#!/bin/bash
# Offers the version that lies here to everybody who has Bebrow for Windows: signs its description, and puts both on the branch "update".
#
#     UPDATE_KEY=… tools/publish-update.sh [--try] BebrowSetup.exe
#
# --try does everything but the push. UPDATE_BRANCH names another branch, for tests.
# The branch holds two commits, which each version replaces: first the installer, then update.json, which names the installer by its
# commit. So whoever still has the description before this one gets the file that belongs to it.
set -euo pipefail
key=${UPDATE_KEY:-}; unset UPDATE_KEY # only the program that signs gets to see it
try=; [ "${1:-}" != --try ] || { try=1; shift; }
[ $# = 1 ] || { sed -n '2,10s/^# \{0,1\}//p' "$0"; exit 1; }
setup=$(realpath "$1")
root=$(git -C "$(dirname "$0")" rev-parse --show-toplevel)
here() { git -C "$root" "$@"; }
sign() { dotnet run --project "$root/windows/tools/Sign" -c Release -- "$@"; }
version=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$root/windows/Directory.Build.props")
branch=${UPDATE_BRANCH:-update}
page=https://github.com/aauusshh/BeBrow
open=$root/windows/update-key.txt
[ -f "$open" ] || { echo "windows/update-key.txt is missing. docs/RELEASING.md says how to make a key."; exit 1; }
to=$(mktemp -d)
cp "$setup" "$to/BebrowSetup.exe"
echo "$version" > "$to/VERSION"
cat > "$to/README.md" <<END
# Updates of Bebrow

Bebrow for Windows looks here once a day. Only a file that is described in \`update.json\` and signed with the key of the project gets installed.

To install Bebrow for the first time, go to [the front page]($page).
END
commit() { # what is in the folder now, after the commits that are given
  local message=$1; shift
  (export GIT_INDEX_FILE; GIT_INDEX_FILE=$(mktemp -u); here --work-tree="$to" add --force "$to"; here commit-tree -m "$message" "$@" "$(here write-tree)")
}
first=$(commit "The installer")
UPDATE_KEY=$key sign sign "$setup" "$version" "$page/raw/$first/BebrowSetup.exe" "$root/docs/notes/$version.md" "$open" "$to/update.json"
second=$(commit "The signed description of it" -p "$first")
[ -z "$try" ] || { echo "Tried only, nothing was pushed: $second"; exit 0; }
here push --force origin "$second:refs/heads/$branch"

# Fetch both the way Bebrow does, and look at them once more.
got=$(mktemp -d)
curl -fsSL --retry 5 --retry-all-errors -o "$got/update.json" "$page/raw/$second/update.json"
curl -fsSL --retry 5 --retry-all-errors -o "$got/BebrowSetup.exe" "$page/raw/$first/BebrowSetup.exe"
sign check "$got/update.json" "$open" "$got/BebrowSetup.exe" "$version"
echo "Everybody who has Bebrow is offered version $version within a day."
