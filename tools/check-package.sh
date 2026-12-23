#!/usr/bin/env bash
# Checks what is inside a NuGet package before it is published.
#
# Usage: check-package.sh [--tag <tag>] <package.nupkg>
#   --tag  the version of the package must be the tag without its leading "v" (the release workflow gives the tag that
#          it was started by, so a tag that does not name the version that was built stops the release)
#
# What is checked (the package is a zip file; it is opened in a temporary folder):
#   1. lib/net8.0/Toykhan.Hattat.dll and lib/net10.0/Toykhan.Hattat.dll are there.
#   2. LICENSE, THIRD-PARTY-NOTICES.md, LICENSES/Unicode-3.0.txt (the Unicode tables are compiled into the library, and the
#      license asks that its text goes with the copies) and the file that the nuspec names as the readme are there.
#   3. The id is Toykhan.Hattat and the license expression of the nuspec is MIT.
#   4. The dependencies are exactly the packages of tools/allowed-packages.txt, and so are those of every target framework.
#   5. Nothing else is in the package: tests, samples, the tools that generate the Unicode tables, debug symbols (they go
#      in the symbols package) and the like are not part of what is published.
#   6. No file name and no file content has a forbidden pattern (binary files too, read as bytes, and the libraries also with
#      the zero bytes of their UTF-16 strings taken out, so that a string of the code is read as well).
#   7. No library has the path of a machine in it: where the files of a person are (/home/, /Users/, /root/, C:\Users\) or where a build runs
#      (/__w/, D:\a\, /tmp/, /var/folders/). Case does not matter, either slash is taken for the other, and a drive can be any letter.
# A symbols package that sits beside the package (the same name with .snupkg) is checked for 6 and 7 as well, with one limit. The portable PDB of
# a library keeps, as embedded sources, the files that the build generated (the assembly attributes, the version information of Nerdbank.GitVersioning,
# the global usings: EmbedUntrackedSources), and the compiler deflates each of them that is longer than about 200 bytes. grep reads the bytes of a
# deflated stream and not the text in it, so a pattern or a path that is only in an embedded source is not found. What those files say is what the
# project says about itself, and the library has the same values (as assembly attributes and as constants), which are read as 6 and 7 say. The names
# of all the source files are in the PDB as they are, and are read. tools/tests/package.test.sh has a case that shows the limit, so that a change of
# it is a change of this text too.
#
# Pattern source, first one that is set, as for tools/check-forbidden.sh (the list is kept outside the repository):
#   1. HATTAT_FORBIDDEN_PATTERNS  one extended regular expression per line
#   2. HATTAT_FORBIDDEN_FILE      path of a file with one expression per line
#   3. git config hattat.forbiddenFile
# A line of the list that begins with the word tree (any case) is a tree line, "tree [!<path> ...] => <expression>" (see check-forbidden.sh). Those
# are for the files of the repository as they are now and not for a package, so this script leaves them out; check-forbidden.sh is the one that
# says when a tree line is wrong. A list that has nothing but tree lines has no pattern for a package, and that is an error, not a clean result.
#
# Exit: 0 clean, 1 something is wrong with the package, 2 no pattern source, usage error, or a check that could not be
# carried out (a pattern list that grep cannot use is an error, never a clean result).
# What was matched is never printed, only where it was found. What this script prints reaches the log of CI, which is public while
# the list is private, so the name of a file that has a forbidden pattern in it is not printed either: it is told by its place in
# the sorted list of the names of the files ("entry 4 of 14"), which whoever has the list can follow to the file. The same holds
# for any other name or value of the package that is printed in a message (a file that must not be there, the id and the
# dependencies of the nuspec, the tag): if a forbidden pattern may be in it, it is not printed. Nor is the pattern list: grep
# and git grep name the pattern in the message of a pattern that they cannot use. So the error output of every command that
# reads the list is thrown away, and a check that fails says only that it could not run, with the tool and the exit status.
set -u

root=$(cd "$(dirname "$0")/.." && pwd)
allowed_file="$root/tools/allowed-packages.txt"

usage() {
    echo "usage: check-package.sh [--tag <tag>] <package.nupkg>" >&2
    exit 2
}

tag=""
while [ $# -gt 0 ]; do
    case "$1" in
        --tag) [ $# -ge 2 ] || usage; tag=$2; shift 2 ;;
        --) shift; break ;;
        -*) usage ;;
        *) break ;;
    esac
done
[ $# -eq 1 ] || usage
package=$1

if [ ! -f "$package" ]; then
    echo "check-package: $package is not a file" >&2
    exit 2
fi
if ! command -v unzip > /dev/null 2>&1; then
    echo "check-package: unzip is needed to open the package" >&2
    exit 2
fi
if [ ! -r "$allowed_file" ]; then
    echo "check-package: cannot read $allowed_file" >&2
    exit 2
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

list="$work/list"
patterns="$work/patterns"
tree_keyword='^[[:space:]]*tree([[:space:]]|$)'
{
    if [ -n "${HATTAT_FORBIDDEN_PATTERNS:-}" ]; then
        printf '%s\n' "$HATTAT_FORBIDDEN_PATTERNS"
    else
        file=${HATTAT_FORBIDDEN_FILE:-$(git config --get hattat.forbiddenFile 2> /dev/null)}
        if [ -n "$file" ] && [ -r "$file" ]; then cat "$file"; fi
    fi
} | tr -d '\r' | LC_ALL=C sed $'1s/^\xef\xbb\xbf//' > "$list"
# grep -a in the three that read the list: a line that has a byte that is not valid in the locale (UTF-8) would be taken for binary and left out
# (grep -v prints a note and not the line), and a pattern that is left out would let everything through. A byte order mark at the start of the list
# (a file that a program of Windows saved) is taken off above for the same reason: the first line would be a pattern with the mark in it, and would
# not begin with the word tree.
grep -a -v -i -E "$tree_keyword" < "$list" | grep -a -v '^[[:space:]]*$' > "$patterns"

if [ ! -s "$patterns" ]; then
    if grep -a -q -i -E "$tree_keyword" < "$list"; then
        echo "check-package: no pattern for a package: every line of the list is a tree line, and those are for the files of the repository, not for a package." >&2
    else
        echo "check-package: no pattern source. Set HATTAT_FORBIDDEN_PATTERNS, HATTAT_FORBIDDEN_FILE or 'git config hattat.forbiddenFile <path>'." >&2
    fi
    exit 2
fi

bad=0

# A violation: the package must not be published.
fail() {
    echo "check-package: $1"
    bad=1
}

# grep exits 0 for a match, 1 for none and above 1 when it failed (a pattern it cannot use, for one). A failure must not be
# read as "no match". The message names the exit status and says that the check could not run; it does not say why, because it
# cannot know (see the top of this file).
# grep_failed <exit status>
grep_failed() {
    echo "check-package: the check could not run: grep failed with exit status $1. The pattern list may not be valid (every pattern has to be an extended regular expression), or grep may have failed; the patterns are never printed." >&2
    exit 2
}

# shown <text>: a name or a value of the package, as it may be printed: the text itself, or a note when a forbidden pattern may be in it
# (when grep cannot say that there is none, the text is not printed either; the scans report the failure).
shown() {
    printf '%s\n' "$1" | grep -i -E -q -f "$patterns" > /dev/null 2>&1
    if [ $? -eq 1 ]; then
        printf '%s' "$1"
    else
        printf '(not printed: it may have a forbidden pattern)'
    fi
}

# shown_name <sorted list of names> <name>: a file name, as it may be printed: the name itself, or its place in the list when a forbidden pattern
# may be in it ("entry 4 of 14").
shown_name() {
    printf '%s\n' "$2" | grep -i -E -q -f "$patterns" > /dev/null 2>&1
    if [ $? -eq 1 ]; then
        printf '%s' "$2"
    else
        place=$(printf '%s\n' "$1" | grep -n -x -F -- "$2" | head -1 | cut -d: -f1)
        printf 'entry %s of %s (its name may have a forbidden pattern, so it is not printed)' "${place:-?}" "$(printf '%s\n' "$1" | grep -c .)"
    fi
}

# The paths of a machine that a library must not have in it, each as the form that a message names, a tab, and an extended regular expression that
# finds it whatever the case, with either slash, and with any letter for a drive. The forms of Windows come first: a path such as C:\Users\x has
# \Users\ in it too, which the general form finds, and the message names the first form that matches.
machine_paths=$(printf '%s\t%s\n' \
    'C:\Users\' '[A-Za-z]:[/\\]Users[/\\]' \
    'D:\a\' '[A-Za-z]:[/\\]a[/\\]' \
    '/home/' '[/\\]home[/\\]' \
    '/Users/' '[/\\]Users[/\\]' \
    '/root/' '[/\\]root[/\\]' \
    '/__w/' '[/\\]__w[/\\]' \
    '/tmp/' '[/\\]tmp[/\\]' \
    '/var/folders/' '[/\\]var[/\\]folders[/\\]')

pkg="$work/package"
mkdir -p "$pkg"
if ! unzip -q -o "$package" -d "$pkg" > /dev/null 2>&1; then
    echo "check-package: $package cannot be opened as a zip file" >&2
    exit 2
fi

# The names of the files of the package, relative to its root, one in each line.
files=$(cd "$pkg" && find . -type f | sed 's|^\./||' | LC_ALL=C sort)
if [ -z "$files" ]; then
    echo "check-package: $package has no files" >&2
    exit 2
fi

has() { printf '%s\n' "$files" | grep -x -F -- "$1" > /dev/null; }

# ---- 1 and 2: what has to be there -------------------------------------------------------------------------------------

for required in lib/net8.0/Toykhan.Hattat.dll lib/net10.0/Toykhan.Hattat.dll LICENSE THIRD-PARTY-NOTICES.md LICENSES/Unicode-3.0.txt; do
    has "$required" || fail "the package has no $required"
done

nuspecs=$(printf '%s\n' "$files" | grep -E '^[^/]+\.nuspec$')
if [ "$(printf '%s\n' "$nuspecs" | grep -c .)" -ne 1 ]; then
    fail "the package must have one .nuspec file at its root"
    nuspec=""
else
    nuspec="$pkg/$nuspecs"
fi

# ---- 3: id, version, license, readme -------------------------------------------------------------------------------------

version=""
if [ -n "$nuspec" ]; then
    id=$(tr -d '\r' < "$nuspec" | sed -n 's|.*<id>\(.*\)</id>.*|\1|p' | head -1)
    [ "$id" = "Toykhan.Hattat" ] || fail "the id of the package is '$(shown "$id")', not Toykhan.Hattat"

    version=$(tr -d '\r' < "$nuspec" | sed -n 's|.*<version>\(.*\)</version>.*|\1|p' | head -1)
    [ -n "$version" ] || fail "the nuspec has no version"

    grep -q '<license type="expression">MIT</license>' "$nuspec" || fail "the license expression of the nuspec is not MIT"

    readme=$(tr -d '\r' < "$nuspec" | sed -n 's|.*<readme>\(.*\)</readme>.*|\1|p' | head -1)
    if [ -z "$readme" ]; then
        fail "the nuspec names no readme"
    else
        has "$readme" || fail "the readme that the nuspec names ($(shown "$readme")) is not in the package"
    fi

    if [ -n "$tag" ]; then
        if [ "$tag" != "v$version" ]; then
            fail "the tag is '$(shown "$tag")' and the version of the package is '$(shown "$version")': the tag must be v followed by the version"
        fi
    fi
fi

# ---- 4: dependencies ---------------------------------------------------------------------------------------------------

expected=$(tr -d '\r' < "$allowed_file" | grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$' | LC_ALL=C sort -u)
if [ -n "$nuspec" ]; then
    # "<target framework><TAB><package id>" for each dependency of the nuspec; "(none)" is a dependency that is in no group.
    dependencies=$(tr -d '\r' < "$nuspec" | awk '
        /<group[ >]/ { group = $0; sub(/.*targetFramework="/, "", group); sub(/".*/, "", group); if (group == $0) { group = "(any)" } next }
        /<\/group>/ { group = ""; next }
        /<dependency / { id = $0; sub(/.*<dependency id="/, "", id); sub(/".*/, "", id); print (group == "" ? "(none)" : group) "\t" id }')

    actual=$(printf '%s\n' "$dependencies" | cut -f2 | grep -v '^$' | LC_ALL=C sort -u)
    if [ "$actual" != "$expected" ]; then
        for extra in $(LC_ALL=C comm -13 <(printf '%s\n' "$expected") <(printf '%s\n' "$actual")); do
            fail "the package depends on $(shown "$extra"), which tools/allowed-packages.txt does not list"
        done
        for missing in $(LC_ALL=C comm -23 <(printf '%s\n' "$expected") <(printf '%s\n' "$actual")); do
            fail "the package does not depend on $(shown "$missing"), which tools/allowed-packages.txt lists"
        done
    fi

    for framework in net8.0 net10.0; do
        in_group=$(printf '%s\n' "$dependencies" | awk -F '\t' -v group="$framework" '$1 == group { print $2 }' | LC_ALL=C sort -u)
        if [ -z "$in_group" ]; then
            fail "the nuspec has no dependencies for $framework"
        elif [ "$in_group" != "$expected" ]; then
            fail "the dependencies of $framework are not those of tools/allowed-packages.txt"
        fi
    done
    for other in $(printf '%s\n' "$dependencies" | cut -f1 | LC_ALL=C sort -u | grep -v -x -e net8.0 -e net10.0 -e ''); do
        fail "the nuspec has dependencies for '$(shown "$other")', which is not a target framework of the library"
    done
fi

# ---- 5: nothing else ----------------------------------------------------------------------------------------------------

while IFS= read -r each; do
    case "$each" in
        '[Content_Types].xml' | _rels/.rels | package/services/metadata/core-properties/*.psmdcp) ;;
        *.nuspec) [ "$each" = "$nuspecs" ] || fail "unexpected file in the package: $(shown_name "$files" "$each")" ;;
        lib/net8.0/Toykhan.Hattat.dll | lib/net8.0/Toykhan.Hattat.xml | lib/net10.0/Toykhan.Hattat.dll | lib/net10.0/Toykhan.Hattat.xml) ;;
        LICENSE | THIRD-PARTY-NOTICES.md) ;;
        LICENSES/*) case "${each#LICENSES/}" in */*) fail "unexpected file in the package: $(shown_name "$files" "$each")" ;; esac ;;
        *)
            if [ -n "${readme:-}" ] && [ "$each" = "$readme" ]; then continue; fi
            fail "unexpected file in the package: $(shown_name "$files" "$each")"
            ;;
    esac
done <<EOT
$files
EOT

# ---- 6 and 7: forbidden patterns and paths of a machine, in the package and in the symbols package that goes with it ---------

# scan <label> <folder>
scan() {
    label=$1
    folder=$2
    names=$(cd "$folder" && find . -type f | sed 's|^\./||' | LC_ALL=C sort)
    total=$(printf '%s\n' "$names" | grep -c .)

    # A name that has a forbidden pattern is told by its place in the list: grep -n puts the number of the line before each name that matches.
    # grep -a: a name that has a byte that is not valid UTF-8 is a line of binary data for grep, which prints a note for it and not the line.
    hits=$(printf '%s\n' "$names" | grep -a -n -i -E -f "$patterns" 2> /dev/null)
    status=$?
    [ "$status" -le 1 ] || grep_failed "$status"
    if [ -n "$hits" ]; then
        printf '%s\n' "$hits" | cut -d: -f1 | while IFS= read -r entry; do
            echo "check-package: forbidden pattern in the name of a file of $label: entry $entry of $total (the name is not printed)"
        done
        bad=1
    fi

    hits=$(cd "$folder" && grep -r -a -l -i -E -f "$patterns" . 2> /dev/null)
    status=$?
    [ "$status" -le 1 ] || grep_failed "$status"
    if [ -n "$hits" ]; then
        printf '%s\n' "$hits" | sed 's|^\./||' | while IFS= read -r each; do
            echo "check-package: forbidden pattern in the content of $label: $(shown_name "$names" "$each")"
        done
        bad=1
    fi

    while IFS= read -r each; do
        case "$each" in
            *.dll | *.pdb | *.exe)
                # The strings of the code are UTF-16. Without the zero bytes, the letters of a string stand side by side, and what is
                # looked for is found whether the string is in UTF-8 or in UTF-16.
                tr -d '\000' < "$folder/$each" | grep -a -q -i -E -f "$patterns" 2> /dev/null
                status=$?
                [ "$status" -le 1 ] || grep_failed "$status"
                if [ "$status" -eq 0 ]; then
                    echo "check-package: forbidden pattern in the strings of $label: $(shown_name "$names" "$each")"
                    bad=1
                fi

                # The first form that is found is named; the C locale, so that the bytes of a library are read as bytes.
                while IFS=$'\t' read -r shape regex; do
                    if LC_ALL=C grep -a -q -i -E -e "$regex" "$folder/$each" || tr -d '\000' < "$folder/$each" | LC_ALL=C grep -a -q -i -E -e "$regex"; then
                        echo "check-package: $label: $(shown_name "$names" "$each") has a path of a machine in it ($shape)"
                        bad=1
                        break
                    fi
                done <<EOT
$machine_paths
EOT
                ;;
        esac
    done <<EOT
$names
EOT
}

scan "the package" "$pkg"

symbols="${package%.nupkg}.snupkg"
if [ "$symbols" != "$package" ] && [ -f "$symbols" ]; then
    mkdir -p "$work/symbols"
    if ! unzip -q -o "$symbols" -d "$work/symbols" > /dev/null 2>&1; then
        echo "check-package: $symbols cannot be opened as a zip file" >&2
        exit 2
    fi
    scan "the symbols package" "$work/symbols"
fi

exit "$bad"
