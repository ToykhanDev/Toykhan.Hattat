#!/usr/bin/env bash
# Exercises tools/check-package.sh and tools/release-notes.sh on packages and changelogs that this script builds by hand in a
# temporary folder. A package here is a zip file with the layout of a NuGet package; the script builds one that passes and
# then breaks it in one way at a time, and expects what the checker says of each.
# Prints one "ok"/"FAIL" line per case and exits 1 if any case fails.
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
checker="$root/tools/check-package.sh"
release_notes="$root/tools/release-notes.sh"

if ! command -v zip > /dev/null 2>&1 || ! command -v unzip > /dev/null 2>&1; then
    echo "FAIL  zip and unzip are needed to build the packages of the cases"
    exit 1
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Isolate from the caller's git configuration and environment: the pattern list is the one that each case gives. The cases run in the
# temporary folder, which is not a repository, so that the configuration of the repository that this script is in (it may name a list)
# is not read either.
export GIT_CONFIG_GLOBAL=/dev/null
export GIT_CONFIG_NOSYSTEM=1
unset HATTAT_FORBIDDEN_FILE HATTAT_FORBIDDEN_PATTERNS
cd "$work" || { echo "FAIL  cannot enter the temporary folder"; exit 1; }

harmless="zz-no-such-word-zz"
secret="zz-secret-zz"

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
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    elif [ $# -ge 3 ] && ! printf '%s\n' "$out" | grep -qF -- "$3"; then
        echo "FAIL  $1 (output does not contain '$3')"
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    else
        echo "ok    $1"
    fi
}

check_absent() {
    # check_absent <description> <text the output must not contain>
    if printf '%s\n' "$out" | grep -qF -- "$2"; then
        echo "FAIL  $1 (the output contains '$2')"
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    else
        echo "ok    $1"
    fi
}

# ---- the package that passes -----------------------------------------------------------------------------------------------

allowed=$(tr -d '\r' < "$root/tools/allowed-packages.txt" | grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$')

# dependency_groups <dependencies of net8.0> <dependencies of net10.0>: the dependencies element of a nuspec, a package id in each line.
dependency_groups() {
    printf '    <dependencies>\n'
    for framework in net8.0 net10.0; do
        if [ "$framework" = net8.0 ]; then ids=$1; else ids=$2; fi
        [ -n "$ids" ] || continue
        printf '      <group targetFramework="%s">\n' "$framework"
        while IFS= read -r id; do
            [ -n "$id" ] || continue
            printf '        <dependency id="%s" version="1.0.0" exclude="Build,Analyzers" />\n' "$id"
        done <<EOT
$ids
EOT
        printf '      </group>\n'
    done
    printf '    </dependencies>\n'
}

# write_nuspec <folder> <version> <license expression> <readme> <dependencies of net8.0> <dependencies of net10.0>
write_nuspec() {
    {
        printf '<?xml version="1.0" encoding="utf-8"?>\n'
        printf '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">\n'
        printf '  <metadata>\n'
        printf '    <id>Toykhan.Hattat</id>\n'
        printf '    <version>%s</version>\n' "$2"
        printf '    <authors>Toykhan</authors>\n'
        printf '    <license type="expression">%s</license>\n' "$3"
        printf '    <readme>%s</readme>\n' "$4"
        printf '    <description>A package that a test made.</description>\n'
        dependency_groups "$5" "$6"
        printf '  </metadata>\n'
        printf '</package>\n'
    } > "$1/Toykhan.Hattat.nuspec"
}

# new_package <folder>: the files of a package that passes, with a harmless pattern list.
new_package() {
    dir=$1
    rm -rf "$dir"
    mkdir -p "$dir/_rels" "$dir/package/services/metadata/core-properties" "$dir/lib/net8.0" "$dir/lib/net10.0" "$dir/LICENSES"
    printf '<?xml version="1.0" encoding="utf-8"?>\n<Types />\n' > "$dir/[Content_Types].xml"
    printf '<?xml version="1.0" encoding="utf-8"?>\n<Relationships />\n' > "$dir/_rels/.rels"
    printf '<coreProperties />\n' > "$dir/package/services/metadata/core-properties/0123456789abcdef0123456789abcdef.psmdcp"
    write_nuspec "$dir" 0.1.0 MIT PACKAGE-README.md "$allowed" "$allowed"
    for framework in net8.0 net10.0; do
        printf 'MZ\000\000a library that a test made\n' > "$dir/lib/$framework/Toykhan.Hattat.dll"
        printf '<doc />\n' > "$dir/lib/$framework/Toykhan.Hattat.xml"
    done
    printf 'MIT License\n' > "$dir/LICENSE"
    printf '# Third-party notices\n' > "$dir/THIRD-PARTY-NOTICES.md"
    printf 'Unicode License v3\n' > "$dir/LICENSES/Unicode-3.0.txt"
    printf 'MIT License of the packages\n' > "$dir/LICENSES/SkiaSharp-HarfBuzzSharp-LICENSE.txt"
    printf '# Toykhan.Hattat\n' > "$dir/PACKAGE-README.md"
}

# pack <folder> <package>: the folder as a zip file.
pack() {
    rm -f "$2"
    (cd "$1" && zip -q -r -X "$2" .)
}

pkg="$work/pkg"
nupkg="$work/Toykhan.Hattat.0.1.0.nupkg"

# case_package <description> <expected exit code> [text that the output must contain]: packs $pkg as it is now and runs the checker.
case_package() {
    pack "$pkg" "$nupkg"
    HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$nupkg"
    check "$@"
}

# ---- a package that passes ---------------------------------------------------------------------------------------------------

new_package "$pkg"
case_package "a package with everything that it needs passes" 0

pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag v0.1.0 "$nupkg"
check "the tag that is v and the version passes" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag v0.1.1 "$nupkg"
check "a tag that names another version is rejected" 1 "the tag is 'v0.1.1' and the version of the package is '0.1.0'"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag 0.1.0 "$nupkg"
check "a tag without the v is rejected" 1 "the tag is '0.1.0'"

# A package that was made without a tag has a prerelease version, which is not the version of a tag.
write_nuspec "$pkg" 0.1.0-g0123abc MIT PACKAGE-README.md "$allowed" "$allowed"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag v0.1.0 "$nupkg"
check "the package of a build without a tag is not the package of the tag" 1 "the version of the package is '0.1.0-g0123abc'"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$nupkg"
check "the same package passes where no tag is given" 0

# ---- dependencies ------------------------------------------------------------------------------------------------------------

new_package "$pkg"
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$allowed"$'\n'"Some.Other.Package" "$allowed"$'\n'"Some.Other.Package"
case_package "a dependency that is not in the list is rejected" 1 "depends on Some.Other.Package"

new_package "$pkg"
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$allowed"$'\n'"Some.Other.Package" "$allowed"
case_package "a dependency of one target framework that is not in the list is rejected" 1 "depends on Some.Other.Package"
check "and the dependencies of that framework are named as wrong" 1 "the dependencies of net8.0"

new_package "$pkg"
first=$(printf '%s\n' "$allowed" | head -1)
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$(printf '%s\n' "$allowed" | tail -n +2)" "$(printf '%s\n' "$allowed" | tail -n +2)"
case_package "a package of the list that is not a dependency is rejected" 1 "does not depend on $first"

new_package "$pkg"
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$allowed" ""
case_package "a package with no dependencies for net10.0 is rejected" 1 "no dependencies for net10.0"

new_package "$pkg"
lowercase=$(printf '%s\n' "$allowed" | tr '[:upper:]' '[:lower:]')
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$lowercase" "$lowercase"
case_package "the names of the dependencies are compared as they are written, with their case" 1 "does not depend on $first"

# ---- license, files that are needed, files that are not allowed -----------------------------------------------------------

new_package "$pkg"
write_nuspec "$pkg" 0.1.0 Apache-2.0 PACKAGE-README.md "$allowed" "$allowed"
case_package "a license expression that is not MIT is rejected" 1 "the license expression of the nuspec is not MIT"

new_package "$pkg"
rm "$pkg/lib/net10.0/Toykhan.Hattat.dll"
case_package "a package without the library of net10.0 is rejected" 1 "the package has no lib/net10.0/Toykhan.Hattat.dll"

new_package "$pkg"
rm "$pkg/lib/net8.0/Toykhan.Hattat.dll"
case_package "a package without the library of net8.0 is rejected" 1 "the package has no lib/net8.0/Toykhan.Hattat.dll"

new_package "$pkg"
rm "$pkg/LICENSE"
case_package "a package without LICENSE is rejected" 1 "the package has no LICENSE"

new_package "$pkg"
rm "$pkg/THIRD-PARTY-NOTICES.md"
case_package "a package without THIRD-PARTY-NOTICES.md is rejected" 1 "the package has no THIRD-PARTY-NOTICES.md"

new_package "$pkg"
rm "$pkg/LICENSES/Unicode-3.0.txt"
case_package "a package without the Unicode license text is rejected" 1 "the package has no LICENSES/Unicode-3.0.txt"

new_package "$pkg"
rm "$pkg/PACKAGE-README.md"
case_package "a package without the readme that its nuspec names is rejected" 1 "the readme that the nuspec names (PACKAGE-README.md) is not in the package"

new_package "$pkg"
write_nuspec "$pkg" 0.1.0 MIT "" "$allowed" "$allowed"
case_package "a nuspec that names no readme is rejected" 1 "the nuspec names no readme"

new_package "$pkg"
printf 'x\n' > "$pkg/Toykhan.Hattat.pdb"
case_package "debug symbols in the package are rejected (they go in the symbols package)" 1 "unexpected file in the package: Toykhan.Hattat.pdb"

new_package "$pkg"
mkdir -p "$pkg/tests"
printf 'x\n' > "$pkg/tests/a-test-asset.txt"
case_package "a test asset in the package is rejected" 1 "unexpected file in the package: tests/a-test-asset.txt"

new_package "$pkg"
printf 'MZ\000\000another library\n' > "$pkg/lib/net8.0/Other.dll"
case_package "a second library in the package is rejected" 1 "unexpected file in the package: lib/net8.0/Other.dll"

new_package "$pkg"
mkdir -p "$pkg/LICENSES/deeper"
printf 'x\n' > "$pkg/LICENSES/deeper/file.txt"
case_package "a folder inside LICENSES is rejected" 1 "unexpected file in the package: LICENSES/deeper/file.txt"

# ---- forbidden patterns and paths of a machine ----------------------------------------------------------------------------

new_package "$pkg"
printf 'has SecretWord here\n' >> "$pkg/PACKAGE-README.md"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a forbidden pattern in a text file is rejected, with the file" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
check_absent "and what matched is not printed" "SecretWord"

new_package "$pkg"
printf 'MZ\000\000bytes SecretWord more bytes\n' > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a forbidden pattern in a library is rejected (the file is read as bytes)" 1 "forbidden pattern in the content of the package: lib/net8.0/Toykhan.Hattat.dll"

new_package "$pkg"
printf 'MZ\000\000S\000e\000c\000r\000e\000t\000W\000o\000r\000d\000\n' > "$pkg/lib/net10.0/Toykhan.Hattat.dll"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a forbidden pattern in a string of a library (UTF-16) is rejected" 1 "forbidden pattern in the strings of the package: lib/net10.0/Toykhan.Hattat.dll"
check_absent "and what matched is not printed in this case either" "SecretWord"

# The name of a file that has a forbidden pattern in it is not printed, wherever the checker meets it: what it prints reaches the log of CI, which is
# public, and the pattern list is private. What it says instead is where the name is: its place in the sorted list of the names of the files of the
# package (14 names here; "LICENSES/my-SecretWord-file.txt" is the 4th, after LICENSE and the two files of LICENSES whose names begin with capitals).
new_package "$pkg"
printf 'x\n' > "$pkg/LICENSES/my-SecretWord-file.txt"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a forbidden pattern in the name of a file is rejected, with the place of the name" 1 "forbidden pattern in the name of a file of the package: entry 4 of 14 (the name is not printed)"
check_absent "and the name is not printed" "SecretWord"
check_absent "nor the part of it that matched, in any case" "secretword"

new_package "$pkg"
printf 'x\n' > "$pkg/LICENSES/my-zz-secret-zz-file.txt"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "a name that has the private word is rejected without printing it" 1 "forbidden pattern in the name of a file of the package: entry 4 of 14"
check_absent "the private word of the name is not in the output" "$secret"

# A name that the rule about the files of the package finds wrong is a name too.
new_package "$pkg"
printf 'x\n' > "$pkg/zz-secret-zz.txt"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "an unexpected file whose name has the private word is rejected" 1 "unexpected file in the package: entry"
check_absent "and its name is not in the output" "$secret"

# A file whose content and name both have the pattern: the content is found, and the file is told by its place and not by its name.
new_package "$pkg"
printf 'has zz-secret-zz here\n' > "$pkg/LICENSES/zz-secret-zz.txt"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "a file whose content has the pattern is rejected" 1 "forbidden pattern in the content of the package: entry"
check_absent "and its name, which has the pattern too, is not in the output" "$secret"

# A library whose name has the pattern, with a path of a machine in it.
new_package "$pkg"
printf 'MZ\000\000built in /home/someone/src\n' > "$pkg/LICENSES/zz-secret-zz.dll"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "a path of a machine in a library whose name has the private word is rejected" 1 "has a path of a machine in it (/home/)"
check_absent "and the name of the library is not in the output" "$secret"

# What the nuspec says, and the tag, are printed in messages: they may have the pattern too.
new_package "$pkg"
write_nuspec "$pkg" 0.1.0 MIT PACKAGE-README.md "$allowed"$'\n'"Some.zz-secret-zz.Package" "$allowed"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" --tag v0.1.1-zz-secret-zz "$nupkg"
check "a dependency and a tag that have the private word are rejected" 1 "depends on"
check_absent "and the private word is not in the output, from the nuspec or from the tag" "$secret"
sed -i.bak 's|<id>Toykhan.Hattat</id>|<id>Toykhan.zz-secret-zz</id>|' "$pkg/Toykhan.Hattat.nuspec" && rm -f "$pkg/Toykhan.Hattat.nuspec.bak"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "an id that has the private word is rejected" 1 "the id of the package is"
check_absent "and it is not in the output" "$secret"

new_package "$pkg"
printf 'MZ\000\000built in /home/someone/src/library\n' > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
case_package "a path under /home/ in a library is rejected" 1 "lib/net8.0/Toykhan.Hattat.dll has a path of a machine in it (/home/)"

new_package "$pkg"
printf 'MZ\000\000/\000h\000o\000m\000e\000/\000x\000\n' > "$pkg/lib/net10.0/Toykhan.Hattat.dll"
case_package "a path under /home/ in a string of a library (UTF-16) is rejected" 1 "lib/net10.0/Toykhan.Hattat.dll has a path of a machine in it (/home/)"

new_package "$pkg"
printf 'MZ\000\000built in C:\\Users\\someone\\source\n' > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
case_package "a path under C:\\Users\\ in a library is rejected" 1 "has a path of a machine in it (C:\\Users\\)"

new_package "$pkg"
printf 'MZ\000\000built in /Users/someone/source\n' > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
case_package "a path under /Users/ in a library is rejected" 1 "has a path of a machine in it (/Users/)"

# The paths of a machine that are looked for: where the files of a person are (/home/, /Users/, /root/, C:\Users\), where a build runs (the folders of a runner of
# GitHub: /__w/ in a container, D:\a\ on Windows; the temporary folders /tmp/ and /var/folders/). Case does not matter, a drive can be any letter, and
# either slash can be used (the message names the form that is in the list, with the drive C: or D:).

# utf16 <text>: the text with a zero byte after each character, as a string of a library is stored.
utf16() {
    local text=$1 i
    for ((i = 0; i < ${#text}; i++)); do
        printf '%s\000' "${text:i:1}"
    done
}

path_case() {
    # path_case <the text in the library> <what the message names> [utf16]
    new_package "$pkg"
    if [ "${3:-}" = utf16 ]; then
        { printf 'MZ\000\000'; utf16 "built in $1"; printf '\n'; } > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
    else
        printf 'MZ\000\000built in %s\n' "$1" > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
    fi
    case_package "a path of a machine in a library is rejected: $1${3:+ ($3)}" 1 "lib/net8.0/Toykhan.Hattat.dll has a path of a machine in it ($2)"
}

path_case '/root/work/library' '/root/'
path_case '/__w/library/library/src' '/__w/'
path_case '/tmp/build-1234/obj' '/tmp/'
path_case '/var/folders/ab/cd/T/build' '/var/folders/'
path_case 'D:\a\library\library\src' 'D:\a\'
path_case 'd:/a/library/library/src' 'D:\a\'
path_case 'c:\users\someone\source' 'C:\Users\'
path_case 'C:/Users/someone/source' 'C:\Users\'
path_case 'E:\USERS\SOMEONE' 'C:\Users\'
path_case '/HOME/someone/src' '/home/'
path_case '/users/someone/src' '/Users/'
path_case '/Root/work' '/root/'
path_case '/tmp/build' '/tmp/' utf16
path_case 'c:\users\someone' 'C:\Users\' utf16

# A name that only looks like one of them is not one: the folder has to be the whole of a part of the path.
new_package "$pkg"
printf 'MZ\000\000homework /homework/ /temporary/ /tmpfile /rooted/ /var/foldersx/ lib\\a\\path a:/b/ Users\n' > "$pkg/lib/net8.0/Toykhan.Hattat.dll"
case_package "text that is only like a path of a machine is not one" 0

new_package "$pkg"
printf 'The sample says /home/someone in a text.\n' >> "$pkg/PACKAGE-README.md"
case_package "a path in a text file is not a path in a library" 0

# The symbols package that sits beside the package is published with it.
new_package "$pkg"
pack "$pkg" "$nupkg"
symbols="$work/Toykhan.Hattat.0.1.0.snupkg"
sym="$work/sym"
rm -rf "$sym"
mkdir -p "$sym/lib/net8.0"
printf 'BSJB a debug file\n' > "$sym/lib/net8.0/Toykhan.Hattat.pdb"
printf '<Types />\n' > "$sym/[Content_Types].xml"
pack "$sym" "$symbols"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$nupkg"
check "a symbols package beside the package that is clean passes" 0
printf 'BSJB has SecretWord in a path\n' > "$sym/lib/net8.0/Toykhan.Hattat.pdb"
pack "$sym" "$symbols"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a forbidden pattern in the symbols package is rejected" 1 "forbidden pattern in the content of the symbols package: lib/net8.0/Toykhan.Hattat.pdb"
printf 'BSJB built in /home/someone/src\n' > "$sym/lib/net8.0/Toykhan.Hattat.pdb"
pack "$sym" "$symbols"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$nupkg"
check "a path of a machine in the symbols package is rejected" 1 "the symbols package: lib/net8.0/Toykhan.Hattat.pdb has a path of a machine in it (/home/)"
printf 'BSJB a debug file\n' > "$sym/lib/net8.0/Toykhan.Hattat.pdb"
printf 'x\n' > "$sym/lib/net8.0/zz-secret-zz.cs"
pack "$sym" "$symbols"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
check "a name in the symbols package that has the private word is rejected, with its place" 1 "forbidden pattern in the name of a file of the symbols package: entry"
check_absent "and the name is not printed" "$secret"
rm -f "$sym/lib/net8.0/zz-secret-zz.cs"

# A portable PDB deflates the sources that it embeds (the files that the build generated), and grep reads the bytes of a deflated stream and not the text in
# it. This case states the limit that the header of check-package.sh names, so that a change of it is a change of that text too: the word is in a source that
# is deflated here as the compiler deflates one, and the check does not find it. (The text is repeated so that deflate makes of it a stream and does not store it.)
embedded="$work/embedded-source"
yes 'internal const string Description = "has SecretWord in it";' | head -50 | gzip -c > "$embedded"
if grep -a -q -i 'secretword' "$embedded"; then
    echo "FAIL  the deflated source of the case has the word in it as it is, so the case shows nothing"
    failures=$((failures + 1))
else
    { printf 'BSJB a debug file\n'; cat "$embedded"; } > "$sym/lib/net8.0/Toykhan.Hattat.pdb"
    pack "$sym" "$symbols"
    HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
    check "a pattern that is only in a deflated embedded source of the symbols package is not found (a known limit, named in the header of check-package.sh)" 0
fi
rm -f "$symbols"

# ---- no pattern source, a pattern list that cannot be used, a package that cannot be read -------------------------------

new_package "$pkg"
pack "$pkg" "$nupkg"
run bash "$checker" "$nupkg"
check "no pattern source fails with exit 2" 2 "no pattern source"

HATTAT_FORBIDDEN_FILE="$work/no-such-file.txt" run bash "$checker" "$nupkg"
check "a pattern file that does not exist fails with exit 2" 2 "no pattern source"

printf '%s\n' "$harmless" > "$work/patterns.txt"
HATTAT_FORBIDDEN_FILE="$work/patterns.txt" run bash "$checker" "$nupkg"
check "the pattern list can be a file" 0

# A line of the list that begins with tree ("tree [!path ...] => expression") is for the files of the repository as they are now, and not for a
# package: this script leaves it out, and the line that is not a tree line next to it is applied as it was. check-forbidden.sh is the one that
# says when a tree line is wrong.
new_package "$pkg"
printf 'has SecretWord here\n' >> "$pkg/PACKAGE-README.md"
printf 'x\n' > "$pkg/LICENSES/my-SecretWord-file.txt"
pack "$pkg" "$nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless$'\n'"tree => secretword" run bash "$checker" "$nupkg"
check "a tree line is not applied to the content or the names of a package" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless$'\n'"tree !docs !other/ => secretword" run bash "$checker" "$nupkg"
check "nor is one that leaves out paths" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless$'\n'"  TREE => secretword" run bash "$checker" "$nupkg"
check "the word tree is the same in any case, after spaces" 0
HATTAT_FORBIDDEN_PATTERNS=$'tree => secretword\nsecretword' run bash "$checker" "$nupkg"
check "a line that is not a tree line, next to a tree line, is applied: the content" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
check "and the name" 1 "forbidden pattern in the name of a file of the package: entry"
check_absent "and the word is not printed" "SecretWord"
printf 'tree => secretword\r\n%s\r\n' "$harmless" > "$work/crlf-patterns.txt"
HATTAT_FORBIDDEN_FILE="$work/crlf-patterns.txt" run bash "$checker" "$nupkg"
check "a list with CRLF line ends: the tree line is left out too" 0
HATTAT_FORBIDDEN_PATTERNS="tree => secretword" run bash "$checker" "$nupkg"
check "a list of tree lines alone has no pattern for a package, which is an error and not a clean result" 2 "every line of the list is a tree line"
check_absent "and the message has not the word" "secretword"
HATTAT_FORBIDDEN_PATTERNS=$'tree !docs => secretword\n\n  \n' run bash "$checker" "$nupkg"
check "and blank lines next to it make no difference" 2 "every line of the list is a tree line"

# A list that a program of Windows saved begins with a byte order mark: its first line is a plain line, or a tree line, as any other.
# And a line that has a byte that is not valid UTF-8 is not left out by grep as a line of a binary file: the word before the byte is looked for.
printf '\357\273\277secretword\n' > "$work/bom-list.txt"
HATTAT_FORBIDDEN_FILE="$work/bom-list.txt" run bash "$checker" "$nupkg"
check "a list that begins with a byte order mark has its first line, a plain line, read as one" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
check_absent "and what matched is not printed" "SecretWord"
printf '\357\273\277tree => secretword\n%s\n' "$harmless" > "$work/bom-list.txt"
HATTAT_FORBIDDEN_FILE="$work/bom-list.txt" run bash "$checker" "$nupkg"
check "and a first line that is a tree line is left out as one" 0
printf '\357\273\277tree => secretword\n' > "$work/bom-list.txt"
HATTAT_FORBIDDEN_FILE="$work/bom-list.txt" run bash "$checker" "$nupkg"
check "and a list of that line alone is a list of tree lines alone" 2 "every line of the list is a tree line"
printf 'zz-fine-zz\nsecretword|zz-\351-zz\n' > "$work/latin1-list.txt"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_FILE="$work/latin1-list.txt" run bash "$checker" "$nupkg"
check "a line with a byte that is not valid UTF-8 is not skipped" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
check_absent "and what matched is not printed in this case either" "SecretWord"
printf 'tree => zz-fine-zz\nsecretword|zz-\351-zz\n' > "$work/latin1-list.txt"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_FILE="$work/latin1-list.txt" run bash "$checker" "$nupkg"
check "and a tree line next to it does not change that" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
printf 'tree => zz-\351-zz\n' > "$work/latin1-list.txt"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_FILE="$work/latin1-list.txt" run bash "$checker" "$nupkg"
check "and a list of one tree line with such a byte is a list of tree lines alone" 2 "every line of the list is a tree line"

# A name of a file that has a byte that is not valid UTF-8 is looked at: grep takes the line for binary data and prints a note instead of it.
new_package "$pkg"
touch "$pkg/LICENSES/my-secretword-$(printf '\351').txt"
pack "$pkg" "$nupkg"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$nupkg"
check "a name with a byte that is not valid UTF-8 is looked at" 1 "forbidden pattern in the name of a file of the package: entry"
check_absent "and the word is not printed" "secretword"

# A pattern list that grep cannot use fails the check and never says what was in it: the output of a check reaches the log of CI, which is
# public, and the list is private. "zz-secret-zz" stands for a private word; no message of the script contains it.
invalid="fine"$'\n'"$secret["
HATTAT_FORBIDDEN_PATTERNS=$invalid run bash "$checker" "$nupkg"
check "a pattern list that grep cannot use fails the check with exit 2" 2 "the check could not run: grep failed with exit status 2"
check_absent "the failed check does not print the pattern" "$secret"
check_absent "and it does not say what failed beyond the tool and its status (it may be the list, it may be grep)" "cannot be applied"

# A grep that prints the pattern list that it was given when it fails, as busybox grep does. FAKE_GREP_FAILS names the kind of call that fails:
# the names of the files, the content of the files, or the strings of a library (each is made by a call with other options).
fake_bin="$work/fake-bin"
mkdir -p "$fake_bin"
{
    printf '#!/usr/bin/env bash\nreal_grep=%q\n' "$(command -v grep)"
    cat <<'EOF'
kind=other; pattern_file=""; previous=""
for argument in "$@"; do
    if [ "$argument" = "-r" ]; then kind=content; fi
    if [ "$previous" = "-f" ]; then pattern_file=$argument; fi
    previous=$argument
done
if [ -n "$pattern_file" ] && [ "$kind" = other ]; then
    case " $* " in
        *" -q "*) kind=strings ;;
        *) kind=names ;;
    esac
fi
if [ "$kind" = "${FAKE_GREP_FAILS:-none}" ]; then
    echo "grep: bad regex '$(cat "$pattern_file")': Unmatched [" >&2
    exit 2
fi
exec "$real_grep" "$@"
EOF
} > "$fake_bin/grep"
chmod +x "$fake_bin/grep"

for kind in names content strings; do
    PATH="$fake_bin:$PATH" FAKE_GREP_FAILS=$kind HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$nupkg"
    check "a grep that fails over the $kind fails the check with exit 2, whatever it prints" 2 "grep failed with exit status 2"
    check_absent "the failed grep over the $kind does not put the pattern into the output" "$secret"
done

run bash "$checker" "$work/no-such-package.nupkg"
check "a package that does not exist fails with exit 2" 2 "is not a file"

printf 'this is not a zip file\n' > "$work/broken.nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$work/broken.nupkg"
check "a file that is not a zip file fails with exit 2" 2 "cannot be opened as a zip file"

HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker"
check "no argument is a usage error" 2 "usage:"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$nupkg" "$nupkg"
check "two packages are a usage error (the glob of the workflow has to find one)" 2 "usage:"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag
check "--tag without a tag is a usage error" 2 "usage:"

# ---- the smoke test of the package stops when it is told to ------------------------------------------------------------------

# A shell that has run the trap for a signal goes on with the script, unless the trap ends it. The smoke test cleans up at HUP, INT and TERM; if it did not
# leave afterwards, the loop over the target frameworks went on with the next "dotnet run" in the folder of the repository (the cleanup goes there before
# it removes the temporary folder). The cases run the script with a "dotnet" of their own that notes the folder it runs in and, the first time, sends the
# signal to the script that called it. The script must then stop with 128 plus the number of the signal, have run "dotnet" once, and have removed its
# folder. Both shells that run it are tried: sh (dash on Ubuntu, ash on Alpine) and bash (Windows and macOS).
smoke="$root/tools/smoke-test-package.sh"
fake_dotnet="$work/fake-dotnet"
smoke_log="$work/smoke-dotnet.log"
mkdir -p "$fake_dotnet" "$work/smoke-feed"
printf 'this is not a package\n' > "$work/smoke-feed/Toykhan.Hattat.0.1.0.nupkg"
printf 'this is not a font\n' > "$work/smoke-font.ttf"
cat > "$fake_dotnet/dotnet" <<'EOF'
#!/bin/sh
echo "$PWD" >> "$FAKE_DOTNET_LOG"
if [ "$FAKE_SIGNAL" != none ] && [ ! -f "$FAKE_DOTNET_LOG.signalled" ]; then
    : > "$FAKE_DOTNET_LOG.signalled"
    kill -s "$FAKE_SIGNAL" "$PPID"
fi
exit 0
EOF
chmod +x "$fake_dotnet/dotnet"

# A signal that was ignored when this script began cannot be trapped by the shells that it starts (a job that runs in the background ignores INT).
catches() { [ "$("$1" -c "trap 'echo caught' $2; kill -s $2 \$\$" 2> /dev/null)" = caught ]; }

for shell in sh bash; do
    for entry in HUP:129 INT:130 TERM:143; do
        signal=${entry%%:*}
        expected=${entry##*:}
        if ! catches "$shell" "$signal"; then
            echo "skip  $signal ends the smoke test under $shell ($signal is ignored where this runs, so a shell cannot trap it)"
            continue
        fi

        rm -f "$smoke_log" "$smoke_log.signalled"
        PATH="$fake_dotnet:$PATH" FAKE_DOTNET_LOG=$smoke_log FAKE_SIGNAL=$signal SMOKE_FONT="$work/smoke-font.ttf" run "$shell" "$smoke" "$work/smoke-feed" net8.0 net10.0
        check "$signal ends the smoke test under $shell with the status $expected" "$expected"

        runs=$(wc -l < "$smoke_log" | tr -d ' ')
        if [ "$runs" -eq 1 ]; then
            echo "ok    after $signal the smoke test does not run the next framework ($shell)"
        else
            echo "FAIL  after $signal the smoke test ran dotnet $runs times under $shell, once was expected; the folders were: $(tr '\n' ' ' < "$smoke_log")"
            failures=$((failures + 1))
        fi

        folder=$(sed -n 1p "$smoke_log")
        if [ -n "$folder" ] && [ ! -e "$folder" ]; then
            echo "ok    after $signal the smoke test has removed its folder ($shell)"
        else
            echo "FAIL  after $signal the folder of the smoke test is still there under $shell: $folder"
            failures=$((failures + 1))
        fi
    done
done

# Without a signal the script runs every framework and ends with the status of the last one, as before.
rm -f "$smoke_log" "$smoke_log.signalled"
PATH="$fake_dotnet:$PATH" FAKE_DOTNET_LOG=$smoke_log FAKE_SIGNAL=none SMOKE_FONT="$work/smoke-font.ttf" run sh "$smoke" "$work/smoke-feed" net8.0 net10.0
check "the smoke test runs each framework when nothing interrupts it" 0 "smoke-test-package: ok"
runs=$(wc -l < "$smoke_log" | tr -d ' ')
if [ "$runs" -eq 2 ]; then echo "ok    and dotnet ran twice"; else echo "FAIL  dotnet ran $runs times, twice was expected"; failures=$((failures + 1)); fi

# ---- the notes of a release --------------------------------------------------------------------------------------------------

cat > "$work/changelog.md" <<'EOF'
# Changelog

Text before the first version.

## [Unreleased]

### Added

- Something that is not released.

## [0.2.0] - 2027-01-02

### Added

- The notes of 0.2.0.

## [0.1.0]

### Added

- The first item of 0.1.0.
- The second item.

### Not in this version

- A thing that is not there.

## [0.0.1] - 2026-01-01

- The oldest one.
EOF

run bash "$release_notes" 0.1.0 "$work/changelog.md"
check "the notes of a version are what is under its heading" 0 "- The second item."
check_absent "and they stop at the next version" "The oldest one"
check_absent "and they do not have the heading" "## [0.1.0]"
case "$out" in
    "### Added"*) echo "ok    the notes start with the first line under the heading, with no blank line before it" ;;
    *) echo "FAIL  the notes start with a blank line or with something else: ${out%%$'\n'*}"; failures=$((failures + 1)) ;;
esac
run bash "$release_notes" 0.2.0 "$work/changelog.md"
check "a heading with a date after the version is found" 0 "The notes of 0.2.0."
check_absent "and the notes of the version before it are not in them" "The first item of 0.1.0"
run bash "$release_notes" 0.1 "$work/changelog.md"
check "a part of a version is not a version" 1 "has no notes under '## [0.1]'"
run bash "$release_notes" 9.9.9 "$work/changelog.md"
check "a version that has no section is an error" 1 "has no notes under '## [9.9.9]'"
run bash "$release_notes" Unreleased "$work/changelog.md"
check "a section that has notes is found by its name" 0 "Something that is not released."

printf '# Changelog\n\n## [1.0.0]\n\n## [0.9.0]\n\n- Old.\n' > "$work/empty.md"
run bash "$release_notes" 1.0.0 "$work/empty.md"
check "a section with nothing in it is an error" 1 "has no notes under '## [1.0.0]'"
run bash "$release_notes" 1.0.0 "$work/no-such-file.md"
check "a changelog that cannot be read is exit 2" 2 "cannot read"
run bash "$release_notes"
check "no version is a usage error" 2 "usage:"

run bash "$release_notes" 0.1.0
check "the changelog of the repository is the default" 0

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
