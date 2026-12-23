#!/usr/bin/env bash
# Downloads the Unicode Character Database 17.0.0 files that tools/unicode reads into artifacts/ucd/17.0.0/ and checks
# each one against its SHA-256 digest in tools/unicode/ucd-17.0.0.sha256.
#
# Usage: fetch.sh [--tests]
#   --tests  also fetch the three conformance test files: BidiTest.txt, BidiCharacterTest.txt, LineBreakTest.txt
#
# A file that is already there is kept if its digest matches the pin; otherwise it is deleted and downloaded again. A
# download goes to a temporary name and is renamed only after its digest matches, so the folder never holds a file that
# was not verified, whatever happens. The files are kept flat, named by the last component of their path on unicode.org.
#
# Environment: HATTAT_UCD_BASE_URL replaces https://www.unicode.org/Public/17.0.0 (tools/tests/unicode.test.sh serves
# fixture files from a file:// URL). Only https:// and file:// are accepted. The pinned digests apply all the same.
#
# The script runs with the bash 3.2 of macOS, with Git Bash on Windows, and with BSD tools: no associative arrays, no
# GNU-only options, and sha256sum is replaced by "shasum -a 256" where it is missing.
#
# Exit: 0 every file is there and verified; 1 a digest does not match, or the pin file cannot be used (a file without a
# digest counts: it cannot be verified); 2 usage error, a tool is missing, or a download failed.
set -u

version=17.0.0
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
pins=$here/ucd-$version.sha256
target=$root/artifacts/ucd/$version

# Path below Public/17.0.0 of each file. The generator reads the first eleven.
data_files="ucd/extracted/DerivedBidiClass.txt ucd/BidiBrackets.txt ucd/BidiMirroring.txt ucd/LineBreak.txt
ucd/EastAsianWidth.txt ucd/Scripts.txt ucd/ScriptExtensions.txt ucd/PropertyValueAliases.txt
ucd/extracted/DerivedGeneralCategory.txt ucd/emoji/emoji-data.txt ucd/DerivedCoreProperties.txt"
test_files="ucd/BidiTest.txt ucd/BidiCharacterTest.txt ucd/auxiliary/LineBreakTest.txt"

usage() {
    echo "usage: fetch.sh [--tests]" >&2
    exit 2
}

want_tests=0
for argument in "$@"; do
    case "$argument" in
        --tests) want_tests=1 ;;
        *) usage ;;
    esac
done

base=${HATTAT_UCD_BASE_URL:-https://www.unicode.org/Public/$version}
base=${base%/}
case "$base" in
    https://*) protocol='=https' ;;
    file://*) protocol='=file' ;;
    *)
        echo "fetch.sh: HATTAT_UCD_BASE_URL must start with https:// or file://" >&2
        exit 2
        ;;
esac

if ! command -v curl > /dev/null 2>&1; then
    echo "fetch.sh: curl is not available" >&2
    exit 2
fi
if command -v sha256sum > /dev/null 2>&1; then
    digest_of() { sha256sum "$1" | awk '{ print $1 }'; }
elif command -v shasum > /dev/null 2>&1; then
    digest_of() { shasum -a 256 "$1" | awk '{ print $1 }'; }
else
    echo "fetch.sh: neither sha256sum nor shasum is available" >&2
    exit 2
fi

# ---- the pins -----------------------------------------------------------------------------------------------------

pin_file_name=${pins#"$root"/}
if [ ! -r "$pins" ]; then
    echo "fetch.sh: cannot read $pin_file_name" >&2
    exit 1
fi

# Every line must be a comment, empty, or "<64 hex digits>, two spaces, <file name>"; a line that is anything else is an
# error, so that a damaged pin can never be skipped without notice.
line_number=0
while IFS= read -r line || [ -n "$line" ]; do
    line_number=$((line_number + 1))
    case "$line" in
        '' | '#'*) continue ;;
    esac
    if ! printf '%s\n' "$line" | grep -Eq '^[0-9a-f]{64}  [A-Za-z0-9._-]+$'; then
        echo "fetch.sh: $pin_file_name line $line_number is not '<SHA-256 digest>  <file name>'" >&2
        exit 1
    fi
done < "$pins"

twice=$(awk '$1 !~ /^#/ && NF > 0 { count[$2]++ } END { for (name in count) if (count[name] > 1) print name }' "$pins")
if [ -n "$twice" ]; then
    echo "fetch.sh: $pin_file_name pins $(echo "$twice" | head -n 1) more than once" >&2
    exit 1
fi

pin_for() { awk -v name="$1" '$1 !~ /^#/ && $2 == name { print $1; exit }' "$pins"; }

files=$data_files
if [ "$want_tests" -eq 1 ]; then
    files="$files $test_files"
fi

# All pins are looked up before anything is downloaded.
for path in $files; do
    name=${path##*/}
    if [ -z "$(pin_for "$name")" ]; then
        echo "fetch.sh: no SHA-256 digest is pinned for $name in $pin_file_name" >&2
        exit 1
    fi
done

# ---- the files ----------------------------------------------------------------------------------------------------

mkdir -p "$target" || exit 2

pending=""
trap 'if [ -n "$pending" ]; then rm -f "$pending"; fi' EXIT

count=0
for path in $files; do
    name=${path##*/}
    expected=$(pin_for "$name")
    final=$target/$name

    if [ -f "$final" ]; then
        if [ "$(digest_of "$final")" = "$expected" ]; then
            echo "  cached      $name"
            count=$((count + 1))
            continue
        fi
        echo "  invalid     $name (its digest does not match the pin; deleted, to be fetched again)"
        rm -f "$final"
    fi

    pending=$(mktemp "$target/.fetch.XXXXXX") || exit 2
    if ! curl -fsSL --retry 3 --connect-timeout 30 --max-time 600 --proto "$protocol" --proto-redir "$protocol" \
        -o "$pending" "$base/$path"; then
        echo "fetch.sh: could not download $name from $base/$path" >&2
        exit 2
    fi
    actual=$(digest_of "$pending")
    if [ "$actual" != "$expected" ]; then
        echo "fetch.sh: $name does not match its pinned digest (pinned $expected, downloaded $actual)" >&2
        exit 1
    fi
    chmod 644 "$pending"
    mv -f "$pending" "$final" || exit 2
    pending=""
    echo "  downloaded  $name"
    count=$((count + 1))
done

echo "fetch.sh: $count files are in ${target#"$root"/}, each with the digest of its pin"
