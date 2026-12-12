#!/usr/bin/env bash
# Writes src/Toykhan.Hattat/Unicode/*.g.cs (the enums and the lookup tables of the Unicode properties) from the Unicode
# 17.0.0 data files in artifacts/ucd/17.0.0. Run "bash tools/unicode/fetch.sh" first to get the files.
#
# Usage: generate.sh [--check]
#   --check  writes nothing; exits 1 if the files in src/Toykhan.Hattat/Unicode are not exactly what would be written
#
# The generator checks every data file against its SHA-256 digest in tools/unicode/ucd-17.0.0.sha256 before it reads
# the file, and has no way to skip that. It stops, and writes nothing, at anything it does not expect in the data. The
# output depends only on the data: running it twice gives the same bytes, on every system.
#
# Options for tools/tests/unicode.test.sh, which runs the generator on copies of the data:
#   --ucd <directory>  the data files    --pins <file>  the digests    --out <directory>  where the files are written
#
# Exit: 0 done, or with --check the files are up to date; 1 with --check the files differ, or a data file does not have
# its pinned digest; 2 the generator could not run (the data is missing or not what was expected, a wrong option, or the
# generator did not build).
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
project=$here/Toykhan.Hattat.UnicodeGen/Toykhan.Hattat.UnicodeGen.csproj

if ! command -v dotnet > /dev/null 2>&1; then
    echo "generate.sh: dotnet is not available" >&2
    exit 2
fi

# Building apart from running keeps a failed build (exit code 2 here) from looking like a failed check (exit code 1).
log=$(mktemp)
trap 'rm -f "$log"' EXIT
if ! dotnet build "$project" -c Release --nologo -v q > "$log" 2>&1; then
    cat "$log" >&2
    echo "generate.sh: the generator did not build" >&2
    exit 2
fi

dotnet run --project "$project" -c Release --no-build --no-launch-profile -- --root "$root" "$@"
