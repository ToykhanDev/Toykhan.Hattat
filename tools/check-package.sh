#!/usr/bin/env bash
# Checks what is inside a NuGet package before it is published.
#
# Usage: check-package.sh [--tag <tag>] <package.nupkg>
#        check-package.sh [--tag <tag>] <Toykhan.Hattat.nupkg> <Toykhan.Hattat.Reports.nupkg>   (either order)
#        check-package.sh [--tag <tag>] <folder that has the two>
#   --tag  the version of each package must be the tag without its leading "v" (the release workflow gives the tag that
#          it was started by, so a tag that does not name the version that was built stops the release)
# A package is known by the id of its nuspec: Toykhan.Hattat (the library) or Toykhan.Hattat.Reports. An id that is neither is wrong. The package of the
# library is checked as it always was. Two packages given together must be one of each, and of one version. A folder must have exactly one
# Toykhan.Hattat.<version>.nupkg and one Toykhan.Hattat.Reports.<version>.nupkg (a symbols package beside either is not read as a package).
#
# What is checked (a package is a zip file; it is opened in a temporary folder):
#   1. The library: lib/net8.0/Toykhan.Hattat.dll and lib/net10.0/Toykhan.Hattat.dll are there.
#      The reports: lib/net8.0/Toykhan.Hattat.Reports.dll and lib/net10.0/Toykhan.Hattat.Reports.dll are there, and the library of Toykhan.Hattat
#      (lib/*/Toykhan.Hattat.dll) is not: the package depends on it and does not carry it.
#   2. LICENSE, and the file that the nuspec names as the readme, are there. The library also has THIRD-PARTY-NOTICES.md and LICENSES/Unicode-3.0.txt
#      (the Unicode tables are compiled into the library, and the license asks that its text goes with the copies). The reports have neither: no
#      third-party code and no Unicode table is in them.
#   3. The id is one of the two and the license expression of the nuspec is MIT.
#   4. The dependencies are exactly the packages of tools/allowed-packages.txt (the library) or of tools/allowed-packages-reports.txt (the reports:
#      Toykhan.Hattat alone), and so are those of every target framework. The reports are bound to the library by the exact version that they were
#      made with, [<own version>], in each target framework; a lower bound, which is what NuGet writes by default, lets in a library that the
#      reports were not made for. (The project binds them by a target that depends on a name inside the SDK, so what this checks is the result.)
#      A package has no reference to a shared framework (Microsoft.AspNetCore.App, say) and none to an assembly of the framework: it depends on
#      packages alone.
#   5. Nothing else is in the package: tests, samples, the tools that generate the Unicode tables, debug symbols (they go
#      in the symbols package) and the like are not part of what is published.
#   6. No file name and no file content has a forbidden pattern (binary files too, read as bytes, and the libraries also with
#      the zero bytes of their UTF-16 strings taken out, so that a string of the code is read as well).
#   7. No library has the path of a machine in it: where the files of a person are (/home/, /Users/, /root/, C:\Users\) or where a build runs
#      (/__w/, D:\a\, /tmp/, /var/folders/). Case does not matter, either slash is taken for the other, and a drive can be any letter.
#   8. The two packages of a pair are of the same version.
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
allowed_core="$root/tools/allowed-packages.txt"
allowed_reports="$root/tools/allowed-packages-reports.txt"

usage() {
    echo "usage: check-package.sh [--tag <tag>] <package.nupkg> | <Toykhan.Hattat.nupkg> <Toykhan.Hattat.Reports.nupkg> | <folder>" >&2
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
[ $# -ge 1 ] && [ $# -le 2 ] || usage

# The packages to check: the arguments, or the two that a folder has.
packages=()
if [ $# -eq 1 ] && [ -d "$1" ]; then
    core_found=("$1"/Toykhan.Hattat.[0-9]*.nupkg)
    reports_found=("$1"/Toykhan.Hattat.Reports.[0-9]*.nupkg)
    if [ "${#core_found[@]}" -ne 1 ] || [ ! -f "${core_found[0]}" ] || [ "${#reports_found[@]}" -ne 1 ] || [ ! -f "${reports_found[0]}" ]; then
        echo "check-package: $1 must have one Toykhan.Hattat.<version>.nupkg and one Toykhan.Hattat.Reports.<version>.nupkg" >&2
        exit 2
    fi
    packages=("${core_found[0]}" "${reports_found[0]}")
else
    packages=("$@")
fi

for package in "${packages[@]}"; do
    if [ ! -f "$package" ]; then
        echo "check-package: $package is not a file" >&2
        exit 2
    fi
done
if ! command -v unzip > /dev/null 2>&1; then
    echo "check-package: unzip is needed to open the package" >&2
    exit 2
fi
for allowed_file in "$allowed_core" "$allowed_reports"; do
    if [ ! -r "$allowed_file" ]; then
        echo "check-package: cannot read $allowed_file" >&2
        exit 2
    fi
done

# package_id <package>: the id of the nuspec at the root of the package, or nothing if it cannot be read (the check of the package says why).
package_id() {
    local name
    name=$(unzip -Z1 "$1" 2> /dev/null | grep -E '^[^/]+\.nuspec$' | head -1)
    [ -n "$name" ] || return 0
    unzip -p "$1" "$name" 2> /dev/null | tr -d '\r' | sed -n 's|.*<id>\(.*\)</id>.*|\1|p' | head -1
}

# Two packages are one of each: the same package twice (or two of the reports) is a mistake of the call, which the glob of a workflow would also make.
if [ "${#packages[@]}" -eq 2 ]; then
    first_id=$(package_id "${packages[0]}")
    second_id=$(package_id "${packages[1]}")
    if [ -n "$first_id" ] && [ "$first_id" = "$second_id" ]; then
        usage
    fi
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

# The id and the version of each package that was checked, for the check of a pair.
checked_ids=()
checked_versions=()

# check_package <package> <number>: everything that is checked of one package (1 to 5, and 6 and 7 for it and for the symbols package beside it).
check_package() {
    local package=$1 number=$2
    local pkg="$work/package-$number"
    local files nuspecs nuspec="" id="" version="" readme="" kind=core expected_file expected expected_name
    local required each framework dependencies references actual extra missing in_group other bound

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

    nuspecs=$(printf '%s\n' "$files" | grep -E '^[^/]+\.nuspec$')
    if [ "$(printf '%s\n' "$nuspecs" | grep -c .)" -ne 1 ]; then
        fail "the package must have one .nuspec file at its root"
    else
        nuspec="$pkg/$nuspecs"
        id=$(tr -d '\r' < "$nuspec" | sed -n 's|.*<id>\(.*\)</id>.*|\1|p' | head -1)
        version=$(tr -d '\r' < "$nuspec" | sed -n 's|.*<version>\(.*\)</version>.*|\1|p' | head -1)
    fi

    # The package is known by its id. An id that is neither is wrong, and the rest is checked as for the library, which says what else is wrong.
    if [ "$id" = Toykhan.Hattat.Reports ]; then kind=reports; fi

    # ---- 1 and 2: what has to be there -----------------------------------------------------------------------------------

    if [ "$kind" = reports ]; then
        required="lib/net8.0/Toykhan.Hattat.Reports.dll lib/net10.0/Toykhan.Hattat.Reports.dll LICENSE"
    else
        required="lib/net8.0/Toykhan.Hattat.dll lib/net10.0/Toykhan.Hattat.dll LICENSE THIRD-PARTY-NOTICES.md LICENSES/Unicode-3.0.txt"
    fi
    for each in $required; do
        has "$each" || fail "the package has no $each"
    done
    if [ "$kind" = reports ]; then
        for each in lib/net8.0/Toykhan.Hattat.dll lib/net10.0/Toykhan.Hattat.dll; do
            has "$each" && fail "the package has the library of Toykhan.Hattat ($each), which it depends on and must not carry"
        done
    fi

    # ---- 3: id, version, license, readme ---------------------------------------------------------------------------------

    if [ -n "$nuspec" ]; then
        if [ "$id" != Toykhan.Hattat ] && [ "$id" != Toykhan.Hattat.Reports ]; then
            fail "the id of the package is '$(shown "$id")', not Toykhan.Hattat or Toykhan.Hattat.Reports"
        fi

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

    # ---- 4: dependencies -------------------------------------------------------------------------------------------------

    if [ "$kind" = reports ]; then
        expected_file=$allowed_reports
        expected_name=tools/allowed-packages-reports.txt
    else
        expected_file=$allowed_core
        expected_name=tools/allowed-packages.txt
    fi
    expected=$(tr -d '\r' < "$expected_file" | grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$' | LC_ALL=C sort -u)
    if [ -n "$nuspec" ]; then
        # "<target framework><TAB><package id><TAB><version that the dependency names>" for each dependency of the nuspec; "(none)" in place of the
        # framework is a dependency that is in no group, and in place of the version is a dependency that names none.
        # Each tag on a line of its own first, so that a dependency that is written on the line of its group is read too.
        dependencies=$(tr -d '\r' < "$nuspec" | sed 's/></>\n</g' | awk '
            /<group[ >]/ { group = $0; sub(/.*targetFramework="/, "", group); sub(/".*/, "", group); if (group == $0) { group = "(any)" } next }
            /<\/group>/ { group = ""; next }
            /<dependency / {
                id = $0; sub(/.*<dependency id="/, "", id); sub(/".*/, "", id)
                bound = "(none)"
                if ($0 ~ / version="/) { bound = $0; sub(/.* version="/, "", bound); sub(/".*/, "", bound) }
                print (group == "" ? "(none)" : group) "\t" id "\t" bound }')

        # A package depends on packages alone: a shared framework (Microsoft.AspNetCore.App, say) or an assembly of the framework would make the
        # package need something that a project that uses it has to have, and is not one of the packages that are listed.
        if tr -d '\r' < "$nuspec" | grep -q -E '<frameworkReferences|<frameworkAssemblies'; then
            references=$(tr -d '\r' < "$nuspec" | sed 's/></>\n</g' | grep -E '<frameworkReference |<frameworkAssembly ' \
                | sed -E 's/.*(name|assemblyName)="([^"]*)".*/\2/' | LC_ALL=C sort -u | tr '\n' ' ')
            fail "the nuspec has references to the framework ($(shown "${references% }")): the package may depend on the packages of $expected_name and nothing else"
        fi

        actual=$(printf '%s\n' "$dependencies" | cut -f2 | grep -v '^$' | LC_ALL=C sort -u)
        if [ "$actual" != "$expected" ]; then
            for extra in $(LC_ALL=C comm -13 <(printf '%s\n' "$expected") <(printf '%s\n' "$actual")); do
                fail "the package depends on $(shown "$extra"), which $expected_name does not list"
            done
            for missing in $(LC_ALL=C comm -23 <(printf '%s\n' "$expected") <(printf '%s\n' "$actual")); do
                fail "the package does not depend on $(shown "$missing"), which $expected_name lists"
            done
        fi

        for framework in net8.0 net10.0; do
            in_group=$(printf '%s\n' "$dependencies" | awk -F '\t' -v group="$framework" '$1 == group { print $2 }' | LC_ALL=C sort -u)
            if [ -z "$in_group" ]; then
                fail "the nuspec has no dependencies for $framework"
            elif [ "$in_group" != "$expected" ]; then
                fail "the dependencies of $framework are not those of $expected_name"
            fi
        done
        for other in $(printf '%s\n' "$dependencies" | cut -f1 | LC_ALL=C sort -u | grep -v -x -e net8.0 -e net10.0 -e ''); do
            fail "the nuspec has dependencies for '$(shown "$other")', which is not a target framework of the library"
        done

        # The reports are bound to the library by the exact version of their own, [<version>], in each target framework.
        if [ "$kind" = reports ] && [ -n "$version" ]; then
            for framework in net8.0 net10.0; do
                bound=$(printf '%s\n' "$dependencies" | awk -F '\t' -v group="$framework" '$1 == group && $2 == "Toykhan.Hattat" { print $3 }')
                if [ -n "$bound" ] && [ "$bound" != "[$version]" ]; then
                    fail "the dependency of $framework on Toykhan.Hattat is '$(shown "$bound")', not the exact version [$(shown "$version")] of this package"
                fi
            done
        fi
    fi

    # ---- 5: nothing else -------------------------------------------------------------------------------------------------

    while IFS= read -r each; do
        case "$each" in
            '[Content_Types].xml' | _rels/.rels | package/services/metadata/core-properties/*.psmdcp) continue ;;
            *.nuspec) [ "$each" = "$nuspecs" ] || fail "unexpected file in the package: $(shown_name "$files" "$each")"; continue ;;
            LICENSE) continue ;;
        esac
        if [ -n "$readme" ] && [ "$each" = "$readme" ]; then continue; fi
        if [ "$kind" = reports ]; then
            case "$each" in
                lib/net8.0/Toykhan.Hattat.Reports.dll | lib/net8.0/Toykhan.Hattat.Reports.xml | lib/net10.0/Toykhan.Hattat.Reports.dll | lib/net10.0/Toykhan.Hattat.Reports.xml) ;;
                # Named where it is required, above.
                lib/net8.0/Toykhan.Hattat.dll | lib/net10.0/Toykhan.Hattat.dll) ;;
                *) fail "unexpected file in the package: $(shown_name "$files" "$each")" ;;
            esac
        else
            case "$each" in
                lib/net8.0/Toykhan.Hattat.dll | lib/net8.0/Toykhan.Hattat.xml | lib/net10.0/Toykhan.Hattat.dll | lib/net10.0/Toykhan.Hattat.xml) ;;
                THIRD-PARTY-NOTICES.md) ;;
                LICENSES/*) case "${each#LICENSES/}" in */*) fail "unexpected file in the package: $(shown_name "$files" "$each")" ;; esac ;;
                *) fail "unexpected file in the package: $(shown_name "$files" "$each")" ;;
            esac
        fi
    done <<EOT
$files
EOT

    scan "the package" "$pkg"

    local symbols="${package%.nupkg}.snupkg"
    if [ "$symbols" != "$package" ] && [ -f "$symbols" ]; then
        mkdir -p "$work/symbols-$number"
        if ! unzip -q -o "$symbols" -d "$work/symbols-$number" > /dev/null 2>&1; then
            echo "check-package: $symbols cannot be opened as a zip file" >&2
            exit 2
        fi
        scan "the symbols package" "$work/symbols-$number"
    fi

    checked_ids+=("$id")
    checked_versions+=("$version")
}

number=0
for package in "${packages[@]}"; do
    number=$((number + 1))
    check_package "$package" "$number"
done

# ---- 8: the two packages are of one version ----------------------------------------------------------------------------------

if [ "${#packages[@]}" -eq 2 ] && [ -n "${checked_versions[0]}" ] && [ -n "${checked_versions[1]}" ] && [ "${checked_versions[0]}" != "${checked_versions[1]}" ]; then
    fail "the two packages are not of one version: '$(shown "${checked_versions[0]}")' and '$(shown "${checked_versions[1]}")'"
fi

exit "$bad"
