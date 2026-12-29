#!/bin/sh
# pack.sh file.tar.gz: what people on Linux download. The program, without tests and benchmarks.
set -e
cd "$(dirname "$0")/../.."
out=$1; case $out in /*) ;; *) out="$OLDPWD/$out" ;; esac
where=$(mktemp -d); to="$where/BeBrow"; mkdir "$to"
cp -r bebrow licenses packaging run.py requirements.txt README.md CHANGELOG.md SECURITY.md LICENSE THIRD_PARTY_LICENSES.md "$to/"
find "$to" -name __pycache__ -type d -prune -exec rm -r {} +
rm -f "$to/packaging/bebrow.ico" "$to/packaging/bebrow.icns" "$to/packaging/bebrow.spec" "$to/packaging/check_build.py" "$to/packaging/start.py"
tar czf "$out" -C "$where" BeBrow
rm -r "${where:?}"
ls -l "$out"
