#!/usr/bin/env bash
# Exercises tools/unicode/fetch.sh and tools/unicode/generate.sh without the network and without touching the
# repository: the download cases run a copy of fetch.sh against a directory of small fixture files (file:// URLs),
# the generator cases write to scratch directories. Prints one "ok"/"FAIL" line per case and exits 1 if any fails.
#
# The generator cases read the real Unicode data files, which must have been fetched first (the cases never download
# them and never skip): bash tools/unicode/fetch.sh
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

failures=0
out=""
rc=0

run() {
    out=$("$@" 2>&1)
    rc=$?
}

check() {
    # check <description> <expected exit code> [text the output must contain]
    if [ "$rc" -ne "$2" ]; then
        echo "FAIL  $1 (exit $rc, expected $2)"
        printf '%s\n' "$out" | tail -15 | sed 's/^/      /'
        failures=$((failures + 1))
    elif [ $# -ge 3 ] && ! printf '%s\n' "$out" | grep -qF -- "$3"; then
        echo "FAIL  $1 (output does not contain '$3')"
        printf '%s\n' "$out" | tail -15 | sed 's/^/      /'
        failures=$((failures + 1))
    else
        echo "ok    $1"
    fi
}

assert() {
    # assert <description> <command...>: the command must succeed
    local description=$1
    shift
    if "$@"; then
        echo "ok    $description"
    else
        echo "FAIL  $description"
        failures=$((failures + 1))
    fi
}

assert_not() {
    # assert_not <description> <command...>: the command must fail
    local description=$1
    shift
    if "$@"; then
        echo "FAIL  $description"
        failures=$((failures + 1))
    else
        echo "ok    $description"
    fi
}

output_lacks() { ! printf '%s\n' "$out" | grep -qF -- "$1"; }

sha256() {
    if command -v sha256sum > /dev/null 2>&1; then
        sha256sum "$1" | awk '{ print $1 }'
    else
        shasum -a 256 "$1" | awk '{ print $1 }'
    fi
}

# ---- what the scripts are specified to do -------------------------------------------------------------------------

# Path on unicode.org below Public/17.0.0/ for each file; the local copy is named by the last component.
data_files="ucd/extracted/DerivedBidiClass.txt ucd/BidiBrackets.txt ucd/BidiMirroring.txt ucd/LineBreak.txt
ucd/EastAsianWidth.txt ucd/Scripts.txt ucd/ScriptExtensions.txt ucd/PropertyValueAliases.txt
ucd/extracted/DerivedGeneralCategory.txt ucd/emoji/emoji-data.txt ucd/DerivedCoreProperties.txt"
test_files="ucd/BidiTest.txt ucd/BidiCharacterTest.txt ucd/auxiliary/LineBreakTest.txt"

generated_files=$(printf '%s\n' BidiClass.g.cs LineBreakClass.g.cs UnicodeScript.g.cs BracketType.g.cs EastAsianWidth.g.cs \
    IndicConjunctBreak.g.cs UnicodeTables.g.cs UnicodeTables.BidiClass.g.cs UnicodeTables.BidiBrackets.g.cs \
    UnicodeTables.BidiMirroring.g.cs UnicodeTables.LineBreak.g.cs UnicodeTables.Script.g.cs \
    UnicodeTables.ScriptExtensions.g.cs UnicodeTables.GeneralCategory.g.cs UnicodeTables.EastAsianWidth.g.cs \
    UnicodeTables.ExtendedPictographic.g.cs UnicodeTables.IndicConjunctBreak.g.cs | LC_ALL=C sort)

# ---- fetch.sh -----------------------------------------------------------------------------------------------------

# A scratch repository layout holding a copy of the script, a pin file that matches the fixture server, and the fixture
# server itself (file contents are made up; only their digests matter).
make_fetch_fixture() {
    # make_fetch_fixture <name>: creates $work/<name>/{tools/unicode,server}; the script finds artifacts/ next to tools/
    local dir=$work/$1 rel
    rm -rf "$dir"
    mkdir -p "$dir/tools/unicode" "$dir/server"
    cp "$root/tools/unicode/fetch.sh" "$dir/tools/unicode/fetch.sh"
    : > "$dir/tools/unicode/ucd-17.0.0.sha256"
    echo "# Digests of the fixture files" >> "$dir/tools/unicode/ucd-17.0.0.sha256"
    for rel in $data_files $test_files; do
        mkdir -p "$dir/server/$(dirname "$rel")"
        printf 'fixture %s\n' "$rel" > "$dir/server/$rel"
        printf '%s  %s\n' "$(sha256 "$dir/server/$rel")" "$(basename "$rel")" >> "$dir/tools/unicode/ucd-17.0.0.sha256"
    done
}

fetch_in() {
    # fetch_in <fixture name> [fetch.sh arguments...]
    local name=$1
    shift
    HATTAT_UCD_BASE_URL="file://$work/$name/server" run bash "$work/$name/tools/unicode/fetch.sh" "$@"
}

ucd_dir() { echo "$work/$1/artifacts/ucd/17.0.0"; }

count_files() { ls -A "$1" 2> /dev/null | wc -l | tr -d ' '; }

# fetch.sh downloads into a hidden ".fetch.*" file next to the target and renames it after verification.
no_download_leftovers() { ! ls -A "$1" 2> /dev/null | grep -q '^\.fetch'; }

make_fetch_fixture f1
fetch_in f1
check "fetch downloads the eleven data files and verifies them" 0
assert "fetch writes the files flat, named by their last path component" \
    sh -c 'for f in DerivedBidiClass BidiBrackets BidiMirroring LineBreak EastAsianWidth Scripts ScriptExtensions PropertyValueAliases DerivedGeneralCategory DerivedCoreProperties; do [ -f "$1/$f.txt" ] || exit 1; done; [ -f "$1/emoji-data.txt" ]' _ "$(ucd_dir f1)"
assert "fetch without --tests leaves the conformance test files out" \
    sh -c '[ ! -e "$1/BidiTest.txt" ] && [ ! -e "$1/BidiCharacterTest.txt" ] && [ ! -e "$1/LineBreakTest.txt" ]' _ "$(ucd_dir f1)"
assert "fetch leaves no temporary file behind" no_download_leftovers "$(ucd_dir f1)"
assert "fetch has downloaded exactly the eleven files" test "$(count_files "$(ucd_dir f1)")" = 11

fetch_in f1 --tests
check "fetch --tests adds the three conformance test files" 0
assert "fetch --tests brings the number of files to fourteen" test "$(count_files "$(ucd_dir f1)")" = 14

rm -rf "$work/f1/server"
fetch_in f1 --tests
check "fetch does not download a file that is already there and matches its digest" 0
assert "fetch says that it used the files it had" output_lacks "downloaded"

make_fetch_fixture f2
printf 'tampered\n' >> "$work/f2/server/ucd/Scripts.txt"
fetch_in f2
check "fetch refuses a download whose digest does not match the pin" 1 "Scripts.txt"
assert_not "fetch does not keep the file that failed verification" test -e "$(ucd_dir f2)/Scripts.txt"
assert "fetch leaves no temporary file behind after a mismatch" no_download_leftovers "$(ucd_dir f2)"

make_fetch_fixture f3
fetch_in f3
printf 'corrupt\n' > "$(ucd_dir f3)/LineBreak.txt"
fetch_in f3
check "fetch replaces a cached file whose digest does not match" 0
assert "the replaced file has the pinned digest" \
    test "$(sha256 "$(ucd_dir f3)/LineBreak.txt")" = "$(awk '$2 == "LineBreak.txt" { print $1 }' "$work/f3/tools/unicode/ucd-17.0.0.sha256")"

make_fetch_fixture f4
fetch_in f4
printf 'corrupt\n' > "$(ucd_dir f4)/LineBreak.txt"
printf 'tampered\n' >> "$work/f4/server/ucd/LineBreak.txt"
fetch_in f4
check "fetch fails when both the cached file and the new download do not match" 1 "LineBreak.txt"
assert_not "fetch removes a cached file that does not match its pin" test -e "$(ucd_dir f4)/LineBreak.txt"

make_fetch_fixture f5
fetch_in f5 --bogus
check "fetch rejects an unknown option" 2 "usage"
assert_not "fetch with an unknown option downloads nothing" test -d "$(ucd_dir f5)"

make_fetch_fixture f6
grep -v ' LineBreak.txt$' "$work/f6/tools/unicode/ucd-17.0.0.sha256" > "$work/f6/pins.new"
cat "$work/f6/pins.new" > "$work/f6/tools/unicode/ucd-17.0.0.sha256"
fetch_in f6
check "fetch fails when no digest is pinned for a file" 1 "digest is pinned for LineBreak.txt"
assert_not "fetch downloads nothing when a pin is missing" test -e "$(ucd_dir f6)/DerivedBidiClass.txt"

make_fetch_fixture f7
awk '$2 == "Scripts.txt" { print substr($1, 1, 63) "  " $2; next } { print }' "$work/f7/tools/unicode/ucd-17.0.0.sha256" > "$work/f7/pins.new"
cat "$work/f7/pins.new" > "$work/f7/tools/unicode/ucd-17.0.0.sha256"
fetch_in f7
check "fetch fails on a pin line that is not a SHA-256 digest" 1 "ucd-17.0.0.sha256"
assert_not "fetch downloads nothing when a pin line is malformed" test -e "$(ucd_dir f7)/DerivedBidiClass.txt"

make_fetch_fixture f8
rm -f "$work/f8/server/ucd/BidiBrackets.txt"
fetch_in f8
check "fetch fails when a file cannot be downloaded" 2 "BidiBrackets.txt"
assert_not "fetch keeps no empty file for a failed download" test -e "$(ucd_dir f8)/BidiBrackets.txt"

make_fetch_fixture f9
fetch_in f9
rm -f "$(ucd_dir f9)/Scripts.txt"
rm -rf "$work/f9/server"
fetch_in f9
check "fetch fails when a missing file cannot be downloaded, even if the others are cached" 2 "Scripts.txt"

HATTAT_UCD_BASE_URL="http://example.invalid/Public" run bash "$root/tools/unicode/fetch.sh" --bogus
check "fetch checks its arguments before it looks at the network" 2 "usage"

make_fetch_fixture f10
HATTAT_UCD_BASE_URL="ftp://example.invalid/Public" run bash "$work/f10/tools/unicode/fetch.sh"
check "fetch accepts only an https or file base URL" 2 "HATTAT_UCD_BASE_URL"

# ---- generate.sh --------------------------------------------------------------------------------------------------

ucd=$root/artifacts/ucd/17.0.0
missing=""
for rel in $data_files; do
    [ -f "$ucd/$(basename "$rel")" ] || missing="$missing $(basename "$rel")"
done
if [ -n "$missing" ]; then
    echo "FAIL  the Unicode data files are missing:$missing"
    echo "      run: bash tools/unicode/fetch.sh"
    exit 1
fi

gen() { run bash "$root/tools/unicode/generate.sh" "$@"; }

listing() { ls -A "$1" 2> /dev/null | LC_ALL=C sort; }

gen --out "$work/out1"
check "generate writes the tables to the output directory" 0
assert "generate writes exactly the documented set of seventeen files" test "$(listing "$work/out1")" = "$generated_files"

starts_with_marker() { [ "$(head -n 1 "$1")" = "// <auto-generated/>" ]; }
ends_with_newline() { [ "$(tail -c 1 "$1" | od -An -tx1 | tr -d ' \n')" = "0a" ]; }
lacks_byte_order_mark() { [ "$(head -c 3 "$1" | od -An -tx1 | tr -d ' \n')" != "efbbbf" ]; }
lacks_carriage_return() { [ "$(tr -cd '\r' < "$1" | wc -c | tr -d ' ')" = "0" ]; }
names_version() { grep -q '17\.0\.0' "$1"; }
under_hook_limit() { [ "$(wc -c < "$1" | tr -d ' ')" -le 1048576 ]; }
every_file() {
    # every_file <predicate> <directory>: the directory has files, and the predicate holds for each of them
    local predicate=$1 file
    for file in "$2"/*; do
        [ -e "$file" ] || { echo "      there are no files in $2"; return 1; }
        "$predicate" "$file" || { echo "      $predicate fails for $(basename "$file")"; return 1; }
    done
}
assert "every generated file begins with the auto-generated marker" every_file starts_with_marker "$work/out1"
assert "every generated file names the Unicode version" every_file names_version "$work/out1"
assert "every generated file ends with a line feed" every_file ends_with_newline "$work/out1"
assert "no generated file starts with a byte order mark" every_file lacks_byte_order_mark "$work/out1"
assert "no generated file contains a carriage return" every_file lacks_carriage_return "$work/out1"
assert "no generated file is larger than the 1 MiB the pre-commit hook allows for a new file" every_file under_hook_limit "$work/out1"

gen --out "$work/out2"
check "generate runs a second time" 0
assert "two runs on the same input produce the same bytes" diff -r "$work/out1" "$work/out2"

gen --check --out "$work/out1"
check "generate --check passes when the files are up to date" 0

gen --check --out "$work/does-not-exist"
check "generate --check fails when the output directory does not exist" 1 "UnicodeTables.g.cs"
assert_not "generate --check does not create the output directory" test -e "$work/does-not-exist"

cp -R "$work/out1" "$work/out3"
printf '// edited by hand\n' >> "$work/out3/UnicodeTables.LineBreak.g.cs"
before=$(sha256 "$work/out3/UnicodeTables.LineBreak.g.cs")
gen --check --out "$work/out3"
check "generate --check fails when a generated file was edited" 1 "UnicodeTables.LineBreak.g.cs"
assert "generate --check names only the file that differs" output_lacks "UnicodeTables.Script.g.cs"
assert "generate --check does not write" test "$(sha256 "$work/out3/UnicodeTables.LineBreak.g.cs")" = "$before"

cp -R "$work/out1" "$work/out4"
rm "$work/out4/BidiClass.g.cs"
gen --check --out "$work/out4"
check "generate --check fails when a generated file is missing" 1 "BidiClass.g.cs"
assert_not "generate --check does not recreate the missing file" test -e "$work/out4/BidiClass.g.cs"

cp -R "$work/out1" "$work/out5"
printf '// an older version of the generator wrote this\n' > "$work/out5/UnicodeTables.Old.g.cs"
gen --check --out "$work/out5"
check "generate --check fails when a generated file is left over from an older run" 1 "UnicodeTables.Old.g.cs"
assert "generate --check does not delete the leftover file" test -f "$work/out5/UnicodeTables.Old.g.cs"

printf '// written by hand\n' > "$work/out5/UnicodeProperties.cs"
printf '// edited by hand\n' >> "$work/out5/UnicodeTables.BidiClass.g.cs"
gen --out "$work/out5"
check "generate rewrites an edited file and removes a leftover generated file" 0
assert_not "the leftover generated file is gone" test -e "$work/out5/UnicodeTables.Old.g.cs"
assert "a file that is not generated (not *.g.cs) is left alone" test -f "$work/out5/UnicodeProperties.cs"
assert "the edited file is back to what the generator writes" diff "$work/out1/UnicodeTables.BidiClass.g.cs" "$work/out5/UnicodeTables.BidiClass.g.cs"

# The real output of the repository: the same check CI runs.
cd "$work" || exit 1
gen --check
check "the generated files in the repository are up to date (run from another directory)" 0
cd "$root" || exit 1

# ---- generate.sh: input checks ------------------------------------------------------------------------------------

# make_ucd_copy <name>: a scratch directory with the eleven data files and a copy of the pin file.
make_ucd_copy() {
    local dir=$work/$1 rel
    rm -rf "$dir"
    mkdir -p "$dir/ucd"
    for rel in $data_files; do
        cp "$ucd/$(basename "$rel")" "$dir/ucd/"
    done
    cp "$root/tools/unicode/ucd-17.0.0.sha256" "$dir/pins"
}

# repin <name> <file name>: the pin of the file is set to its current digest, so that only the content checks apply.
repin() {
    local dir=$work/$1 new
    new=$(sha256 "$dir/ucd/$2")
    awk -v name="$2" -v digest="$new" '$2 == name { print digest "  " name; next } { print }' "$dir/pins" > "$dir/pins.new"
    cat "$dir/pins.new" > "$dir/pins"
}

gen_copy() { gen --ucd "$work/$1/ucd" --pins "$work/$1/pins" --out "$work/$1/out"; }

make_ucd_copy c1
gen_copy c1
check "generate works on a copy of the data files with their own pin file" 0
assert "the copy gives the same files as the original" diff -r "$work/out1" "$work/c1/out"

make_ucd_copy c2
printf '\n' >> "$work/c2/ucd/Scripts.txt"
gen_copy c2
check "generate refuses a data file whose digest does not match its pin" 1 "Scripts.txt"
assert_not "generate writes nothing when a digest does not match" test -e "$work/c2/out"

make_ucd_copy c3
printf '\n' >> "$work/c3/ucd/Scripts.txt"
run bash "$root/tools/unicode/generate.sh" --check --ucd "$work/c3/ucd" --pins "$work/c3/pins" --out "$work/out1"
check "generate --check refuses a data file whose digest does not match its pin" 1 "Scripts.txt"

make_ucd_copy c4
rm "$work/c4/ucd/LineBreak.txt"
gen_copy c4
check "generate fails when a data file is missing" 2 "LineBreak.txt"

make_ucd_copy c5
grep -v ' Scripts.txt$' "$work/c5/pins" > "$work/c5/pins.new"
cat "$work/c5/pins.new" > "$work/c5/pins"
gen_copy c5
check "generate fails when no digest is pinned for a data file" 1 "digest is pinned for Scripts.txt"
assert_not "generate writes nothing when a pin is missing" test -e "$work/c5/out"

make_ucd_copy c6
awk '/^[0-9A-F.]+ +; CM #/ && !done { sub(/; CM/, "; ZZ"); done = 1 } { print }' "$work/c6/ucd/LineBreak.txt" > "$work/c6/new"
cat "$work/c6/new" > "$work/c6/ucd/LineBreak.txt"
repin c6 LineBreak.txt
gen_copy c6
check "generate fails on a Line_Break class it does not know" 2 "ZZ"
assert_not "generate writes nothing for a class it does not know" test -e "$work/c6/out"

make_ucd_copy c7
printf '0041..005A     ; W  # a second, overlapping line\n' >> "$work/c7/ucd/EastAsianWidth.txt"
repin c7 EastAsianWidth.txt
gen_copy c7
check "generate fails when two lines of a data file cover the same code point" 2 "U+0041"

make_ucd_copy c8
printf 'not a data line\n' >> "$work/c8/ucd/Scripts.txt"
repin c8 Scripts.txt
gen_copy c8
check "generate fails on a line it cannot read" 2 "Scripts.txt"

make_ucd_copy c9
grep -v '^0378\.\.0379 ' "$work/c9/ucd/DerivedGeneralCategory.txt" > "$work/c9/new"
cat "$work/c9/new" > "$work/c9/ucd/DerivedGeneralCategory.txt"
repin c9 DerivedGeneralCategory.txt
gen_copy c9
check "generate fails when the general category file leaves a code point out" 2 "U+0378"

make_ucd_copy c10
awk '/^0028 *; 0029; o/ { sub(/; o/, "; c") } { print }' "$work/c10/ucd/BidiBrackets.txt" > "$work/c10/new"
cat "$work/c10/new" > "$work/c10/ucd/BidiBrackets.txt"
repin c10 BidiBrackets.txt
gen_copy c10
check "generate fails when two paired brackets are not an opening and a closing one" 2 "U+0028"

make_ucd_copy c11
sed 's/^# Version: 17.0$/# Version: 16.0/' "$work/c11/ucd/emoji-data.txt" > "$work/c11/new"
cat "$work/c11/new" > "$work/c11/ucd/emoji-data.txt"
repin c11 emoji-data.txt
gen_copy c11
check "generate fails on a data file of another Unicode version" 2 "17.0"

# ---- the script that wraps the generator ---------------------------------------------------------------------------

run bash "$root/tools/unicode/generate.sh" --bogus
check "generate rejects an unknown option" 2 "usage"

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
echo "all cases passed"
