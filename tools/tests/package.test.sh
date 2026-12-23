#!/usr/bin/env bash
# Exercises tools/check-package.sh, tools/check-licenses.sh, tools/smoke-test-package.sh and tools/release-notes.sh on packages, project files
# and changelogs that this script builds by hand in a temporary folder. A package here is a zip file with the layout of a NuGet package; the script builds one that passes and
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

# dependency_groups <dependencies of net8.0> <dependencies of net10.0>: the dependencies element of a nuspec, a package id in each line. The version
# that each dependency names is dependency_version_net8 and dependency_version_net10 (dependency_version, or 1.0.0, if they are not set).
dependency_groups() {
    printf '    <dependencies>\n'
    for framework in net8.0 net10.0; do
        if [ "$framework" = net8.0 ]; then ids=$1; bound=${dependency_version_net8:-${dependency_version:-1.0.0}}; else ids=$2; bound=${dependency_version_net10:-${dependency_version:-1.0.0}}; fi
        [ -n "$ids" ] || continue
        printf '      <group targetFramework="%s">\n' "$framework"
        while IFS= read -r id; do
            [ -n "$id" ] || continue
            printf '        <dependency id="%s" version="%s" exclude="Build,Analyzers" />\n' "$id" "$bound"
        done <<EOT
$ids
EOT
        printf '      </group>\n'
    done
    printf '    </dependencies>\n'
}

# write_nuspec <folder> <version> <license expression> <readme> <dependencies of net8.0> <dependencies of net10.0>
# The id is nuspec_id (Toykhan.Hattat if it is not set), and so is the name of the file.
write_nuspec() {
    local package_id=${nuspec_id:-Toykhan.Hattat}
    {
        printf '<?xml version="1.0" encoding="utf-8"?>\n'
        printf '<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd">\n'
        printf '  <metadata>\n'
        printf '    <id>%s</id>\n' "$package_id"
        printf '    <version>%s</version>\n' "$2"
        printf '    <authors>Toykhan</authors>\n'
        printf '    <license type="expression">%s</license>\n' "$3"
        printf '    <readme>%s</readme>\n' "$4"
        printf '    <description>A package that a test made.</description>\n'
        dependency_groups "$5" "$6"
        printf '  </metadata>\n'
        printf '</package>\n'
    } > "$1/$package_id.nuspec"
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

# A reference to a shared framework or to an assembly of the framework is not a package, and is not on the list; the two packages are checked for it.
add_framework_reference() {
    sed -i "s|^  </metadata>|    <frameworkReferences>\n      <group targetFramework=\"net8.0\">\n        <frameworkReference name=\"Microsoft.AspNetCore.App\" />\n      </group>\n      <group targetFramework=\"net10.0\">\n        <frameworkReference name=\"Microsoft.AspNetCore.App\" />\n      </group>\n    </frameworkReferences>\n  </metadata>|" "$1"
}
add_framework_assembly() {
    sed -i "s|^  </metadata>|    <frameworkAssemblies>\n      <frameworkAssembly assemblyName=\"System.Web\" targetFramework=\"net8.0\" />\n    </frameworkAssemblies>\n  </metadata>|" "$1"
}

new_package "$pkg"
add_framework_reference "$pkg/Toykhan.Hattat.nuspec"
case_package "a library that needs a shared framework is rejected" 1 "references to the framework (Microsoft.AspNetCore.App)"

new_package "$pkg"
add_framework_assembly "$pkg/Toykhan.Hattat.nuspec"
case_package "a library that needs an assembly of the framework is rejected" 1 "references to the framework (System.Web)"

# A dependency that is written on the line of its group is read as well as one that has a line of its own: here the one that is not listed.
new_package "$pkg"
sed -i 's|<group targetFramework="net8.0">|<group targetFramework="net8.0"><dependency id="Some.Other.Package" version="1.0.0" />|' "$pkg/Toykhan.Hattat.nuspec"
case_package "a dependency that is written on the line of its group is read" 1 "depends on Some.Other.Package"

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

# ---- the package of the reports, and the two packages together ----------------------------------------------------------------

# The package of Toykhan.Hattat.Reports is known by the id of its nuspec. It has the library of the reports for each target framework, LICENSE and the
# readme that its nuspec names, and nothing else: the Unicode tables and the native libraries are in Toykhan.Hattat, which it depends on, and which it
# is bound to by the exact version that it was made with. It depends on nothing else.
rep_version=0.3.0-alpha.1
rpkg="$work/rpkg"
rnupkg="$work/Toykhan.Hattat.Reports.$rep_version.nupkg"
cnupkg="$work/Toykhan.Hattat.$rep_version.nupkg"

# new_reports_package <folder> [<version>]: the files of a package of the reports that passes.
new_reports_package() {
    local dir=$1 ver=${2:-$rep_version}
    rm -rf "$dir"
    mkdir -p "$dir/_rels" "$dir/package/services/metadata/core-properties" "$dir/lib/net8.0" "$dir/lib/net10.0"
    printf '<?xml version="1.0" encoding="utf-8"?>\n<Types />\n' > "$dir/[Content_Types].xml"
    printf '<?xml version="1.0" encoding="utf-8"?>\n<Relationships />\n' > "$dir/_rels/.rels"
    printf '<coreProperties />\n' > "$dir/package/services/metadata/core-properties/0123456789abcdef0123456789abcdef.psmdcp"
    nuspec_id=Toykhan.Hattat.Reports dependency_version="[$ver]" write_nuspec "$dir" "$ver" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
    for framework in net8.0 net10.0; do
        printf 'MZ\000\000a library of the reports that a test made\n' > "$dir/lib/$framework/Toykhan.Hattat.Reports.dll"
        printf '<doc />\n' > "$dir/lib/$framework/Toykhan.Hattat.Reports.xml"
    done
    printf 'MIT License\n' > "$dir/LICENSE"
    printf '# Toykhan.Hattat.Reports\n' > "$dir/PACKAGE-README.md"
}

# case_reports <description> <expected exit code> [text that the output must contain]: packs $rpkg as it is now and runs the checker.
case_reports() {
    pack "$rpkg" "$rnupkg"
    HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$rnupkg"
    check "$@"
}

# make_core <version>: the package of the library, of that version, beside the package of the reports.
make_core() {
    new_package "$pkg"
    write_nuspec "$pkg" "$1" MIT PACKAGE-README.md "$allowed" "$allowed"
    pack "$pkg" "$cnupkg"
}

# case_pair <description> <expected exit code> [text that the output must contain]: the two packages as they are now, as one call.
case_pair() {
    HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$cnupkg" "$rnupkg"
    check "$@"
}

new_reports_package "$rpkg"
case_reports "a package of the reports with everything that it needs passes (no Unicode license text, no notices of third parties)" 0

new_reports_package "$rpkg"
add_framework_reference "$rpkg/Toykhan.Hattat.Reports.nuspec"
case_reports "a package of the reports that needs a shared framework is rejected" 1 "references to the framework (Microsoft.AspNetCore.App)"

new_reports_package "$rpkg"
pack "$rpkg" "$rnupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag "v$rep_version" "$rnupkg"
check "the tag that is v and the version of the package of the reports passes" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag v0.3.0-alpha.2 "$rnupkg"
check "a tag that names another version of the package of the reports is rejected" 1 "the tag is 'v0.3.0-alpha.2' and the version of the package is '$rep_version'"

reports_list=$(tr -d '\r' < "$root/tools/allowed-packages-reports.txt" 2> /dev/null | grep -v -e '^[[:space:]]*#' -e '^[[:space:]]*$')
if [ "$reports_list" = "Toykhan.Hattat" ]; then
    echo "ok    the only dependency that the reports may have is Toykhan.Hattat (tools/allowed-packages-reports.txt)"
else
    echo "FAIL  tools/allowed-packages-reports.txt must list Toykhan.Hattat and nothing else; it lists: $(printf '%s' "$reports_list" | tr '\n' ' ')"
    failures=$((failures + 1))
fi

# The bond to Toykhan.Hattat is the exact version, in each target framework: the lower bound that NuGet writes by default lets a newer library in,
# and the reports are made for one.
new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version=$rep_version write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "a bond to Toykhan.Hattat that is a lower bound (the version alone), in both frameworks, is rejected" 1 "not the exact version [$rep_version]"
check "and net8.0 is named" 1 "the dependency of net8.0 on Toykhan.Hattat"
check "and net10.0 is named" 1 "the dependency of net10.0 on Toykhan.Hattat"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version_net8=$rep_version dependency_version_net10="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "a lower bound in net8.0 alone is rejected" 1 "the dependency of net8.0 on Toykhan.Hattat"
check_absent "and net10.0, which is right, is not named" "the dependency of net10.0"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version_net8="[$rep_version]" dependency_version_net10=$rep_version write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "a lower bound in net10.0 alone is rejected" 1 "the dependency of net10.0 on Toykhan.Hattat"
check_absent "and net8.0, which is right, is not named" "the dependency of net8.0"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version, 2.0.0)" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "a range that has an upper bound is not the exact version" 1 "not the exact version [$rep_version]"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[0.1.0]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "an exact version of another version of the library is rejected: it is the version that the package has" 1 "the dependency of net8.0 on Toykhan.Hattat is '[0.1.0]'"

new_reports_package "$rpkg"
sed -i.bak 's| version="\[[^"]*\]"||' "$rpkg/Toykhan.Hattat.Reports.nuspec" && rm -f "$rpkg/Toykhan.Hattat.Reports.nuspec.bak"
case_reports "a dependency that names no version is rejected" 1 "the dependency of net8.0 on Toykhan.Hattat is '(none)'"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md "Toykhan.Hattat"$'\n'"Some.Other.Package" Toykhan.Hattat
case_reports "a dependency of the reports other than Toykhan.Hattat is rejected" 1 "depends on Some.Other.Package, which tools/allowed-packages-reports.txt does not list"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md "Toykhan.Hattat"$'\n'"SkiaSharp" "Toykhan.Hattat"$'\n'"SkiaSharp"
case_reports "a package that the library has and the reports do not use directly (SkiaSharp) is rejected" 1 "depends on SkiaSharp"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md "" ""
case_reports "a package of the reports that depends on nothing is rejected" 1 "does not depend on Toykhan.Hattat, which tools/allowed-packages-reports.txt lists"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md "Toykhan.Hattat" ""
case_reports "a package of the reports with no dependencies for net10.0 is rejected" 1 "no dependencies for net10.0"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[zz-secret-zz]" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
pack "$rpkg" "$rnupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$rnupkg"
check "a bond that has the private word is rejected" 1 "not the exact version"
check_absent "and the private word is not in the output" "$secret"

new_reports_package "$rpkg"
printf 'MZ\000\000the library of the core\n' > "$rpkg/lib/net8.0/Toykhan.Hattat.dll"
case_reports "the library of Toykhan.Hattat inside the package of the reports is rejected (it depends on it, and does not carry it)" 1 "the package has the library of Toykhan.Hattat (lib/net8.0/Toykhan.Hattat.dll)"

new_reports_package "$rpkg"
printf 'MZ\000\000the library of the core\n' > "$rpkg/lib/net10.0/Toykhan.Hattat.dll"
case_reports "and so is the one of net10.0" 1 "the package has the library of Toykhan.Hattat (lib/net10.0/Toykhan.Hattat.dll)"

new_reports_package "$rpkg"
rm "$rpkg/lib/net8.0/Toykhan.Hattat.Reports.dll"
case_reports "a package without the library of the reports for net8.0 is rejected" 1 "the package has no lib/net8.0/Toykhan.Hattat.Reports.dll"

new_reports_package "$rpkg"
rm "$rpkg/lib/net10.0/Toykhan.Hattat.Reports.dll"
case_reports "a package without the library of the reports for net10.0 is rejected" 1 "the package has no lib/net10.0/Toykhan.Hattat.Reports.dll"

new_reports_package "$rpkg"
rm "$rpkg/LICENSE"
case_reports "a package of the reports without LICENSE is rejected" 1 "the package has no LICENSE"

new_reports_package "$rpkg"
rm "$rpkg/PACKAGE-README.md"
case_reports "a package of the reports without the readme that its nuspec names is rejected" 1 "the readme that the nuspec names (PACKAGE-README.md) is not in the package"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" MIT "" Toykhan.Hattat Toykhan.Hattat
case_reports "a nuspec of the reports that names no readme is rejected" 1 "the nuspec names no readme"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="[$rep_version]" write_nuspec "$rpkg" "$rep_version" Apache-2.0 PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
case_reports "a license expression of the reports that is not MIT is rejected" 1 "the license expression of the nuspec is not MIT"

new_reports_package "$rpkg"
mkdir -p "$rpkg/LICENSES"
printf 'Unicode License v3\n' > "$rpkg/LICENSES/Unicode-3.0.txt"
case_reports "the Unicode license text in the package of the reports is rejected: the tables are not in it" 1 "unexpected file in the package: LICENSES/Unicode-3.0.txt"

new_reports_package "$rpkg"
printf '# Third-party notices\n' > "$rpkg/THIRD-PARTY-NOTICES.md"
case_reports "the notices of third parties in the package of the reports are rejected: no third-party code is in it" 1 "unexpected file in the package: THIRD-PARTY-NOTICES.md"

new_reports_package "$rpkg"
printf 'MZ\000\000another library\n' > "$rpkg/lib/net8.0/Other.dll"
case_reports "a second library in the package of the reports is rejected" 1 "unexpected file in the package: lib/net8.0/Other.dll"

new_reports_package "$rpkg"
printf 'x\n' > "$rpkg/Toykhan.Hattat.Reports.pdb"
case_reports "debug symbols in the package of the reports are rejected (they go in the symbols package)" 1 "unexpected file in the package: Toykhan.Hattat.Reports.pdb"

new_reports_package "$rpkg"
sed -i.bak 's|<id>Toykhan.Hattat.Reports</id>|<id>Toykhan.Hattat.Other</id>|' "$rpkg/Toykhan.Hattat.Reports.nuspec" && rm -f "$rpkg/Toykhan.Hattat.Reports.nuspec.bak"
case_reports "an id that is neither of the two is rejected" 1 "the id of the package is 'Toykhan.Hattat.Other'"

new_reports_package "$rpkg"
sed -i.bak 's|<id>Toykhan.Hattat.Reports</id>|<id>Toykhan.zz-secret-zz</id>|' "$rpkg/Toykhan.Hattat.Reports.nuspec" && rm -f "$rpkg/Toykhan.Hattat.Reports.nuspec.bak"
pack "$rpkg" "$rnupkg"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash "$checker" "$rnupkg"
check "an id that has the private word is rejected" 1 "the id of the package is"
check_absent "and it is not in the output" "$secret"

new_reports_package "$rpkg"
sed -i.bak 's|<id>Toykhan.Hattat.Reports</id>|<id>Toykhan.Hattat</id>|' "$rpkg/Toykhan.Hattat.Reports.nuspec" && rm -f "$rpkg/Toykhan.Hattat.Reports.nuspec.bak"
case_reports "the files of the reports under the id of the library are the files of a package that is not the library" 1 "the package has no lib/net8.0/Toykhan.Hattat.dll"

# What the checks that every package has see in the package of the reports.
new_reports_package "$rpkg"
printf 'has SecretWord here\n' >> "$rpkg/PACKAGE-README.md"
pack "$rpkg" "$rnupkg"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash "$checker" "$rnupkg"
check "a forbidden pattern in the package of the reports is rejected, with the file" 1 "forbidden pattern in the content of the package: PACKAGE-README.md"
check_absent "and what matched is not printed" "SecretWord"

new_reports_package "$rpkg"
printf 'MZ\000\000built in /home/someone/src/reports\n' > "$rpkg/lib/net10.0/Toykhan.Hattat.Reports.dll"
case_reports "a path of a machine in the library of the reports is rejected" 1 "lib/net10.0/Toykhan.Hattat.Reports.dll has a path of a machine in it (/home/)"

new_reports_package "$rpkg"
pack "$rpkg" "$rnupkg"
rsym="$work/rsym"
rm -rf "$rsym"
mkdir -p "$rsym/lib/net8.0"
printf 'BSJB built in /home/someone/src\n' > "$rsym/lib/net8.0/Toykhan.Hattat.Reports.pdb"
printf '<Types />\n' > "$rsym/[Content_Types].xml"
pack "$rsym" "$work/Toykhan.Hattat.Reports.$rep_version.snupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$rnupkg"
check "a path of a machine in the symbols package of the reports is rejected" 1 "the symbols package: lib/net8.0/Toykhan.Hattat.Reports.pdb has a path of a machine in it (/home/)"
rm -f "$work/Toykhan.Hattat.Reports.$rep_version.snupkg"

# ---- the two packages in one call ------------------------------------------------------------------------------------------

new_reports_package "$rpkg"
pack "$rpkg" "$rnupkg"
make_core "$rep_version"
case_pair "the package of the library and the package of the reports, of one version, pass" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$rnupkg" "$cnupkg"
check "in either order" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag "v$rep_version" "$cnupkg" "$rnupkg"
check "with the tag that is v and their version" 0
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag v0.3.0-alpha.2 "$cnupkg" "$rnupkg"
check "a tag that names another version stops the pair" 1 "the tag is 'v0.3.0-alpha.2'"

make_core 0.3.0-alpha.2
case_pair "two packages of different versions are rejected, each of them being right alone" 1 "the two packages are not of one version: '0.3.0-alpha.2' and '$rep_version'"
make_core "$rep_version"

new_reports_package "$rpkg"
nuspec_id=Toykhan.Hattat.Reports dependency_version="$rep_version" write_nuspec "$rpkg" "$rep_version" MIT PACKAGE-README.md Toykhan.Hattat Toykhan.Hattat
pack "$rpkg" "$rnupkg"
case_pair "the package of the reports is checked in a pair too: its bond that is a lower bound is found" 1 "the dependency of net8.0 on Toykhan.Hattat"

new_reports_package "$rpkg"
pack "$rpkg" "$rnupkg"
new_package "$pkg"
write_nuspec "$pkg" "$rep_version" MIT PACKAGE-README.md "$allowed" "$allowed"
rm "$pkg/LICENSE"
pack "$pkg" "$cnupkg"
case_pair "and so is the package of the library: a missing LICENSE is found" 1 "the package has no LICENSE"

make_core "$rep_version"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$cnupkg" "$cnupkg"
check "the package of the library twice is a usage error" 2 "usage:"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$rnupkg" "$rnupkg"
check "and so is the package of the reports twice" 2 "usage:"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$cnupkg" "$rnupkg" "$rnupkg"
check "three packages are a usage error" 2 "usage:"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$cnupkg" "$work/no-such-package.nupkg"
check "a package of the pair that does not exist fails with exit 2" 2 "is not a file"

# A folder: the package of the library and the package of the reports that are in it (the symbols packages beside them are not packages here).
folder="$work/feed"
rm -rf "$folder"
mkdir -p "$folder"
cp "$cnupkg" "$rnupkg" "$folder/"
rm -rf "$rsym"
mkdir -p "$rsym/lib/net8.0"
printf 'BSJB a debug file\n' > "$rsym/lib/net8.0/Toykhan.Hattat.pdb"
printf '<Types />\n' > "$rsym/[Content_Types].xml"
pack "$rsym" "$folder/Toykhan.Hattat.$rep_version.snupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" --tag "v$rep_version" "$folder"
check "a folder with the two packages is the same as the two packages" 0
rm -f "$folder/Toykhan.Hattat.Reports.$rep_version.nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$folder"
check "a folder that has only the package of the library is an error: both are published" 2 "Toykhan.Hattat.Reports.<version>.nupkg"
cp "$rnupkg" "$folder/"
rm -f "$folder/Toykhan.Hattat.$rep_version.nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$folder"
check "and one that has only the package of the reports is too" 2 "one Toykhan.Hattat.<version>.nupkg"
cp "$cnupkg" "$folder/"
cp "$cnupkg" "$folder/Toykhan.Hattat.0.3.0-alpha.3.nupkg"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$folder"
check "and one that has two packages of the library is too" 2 "one Toykhan.Hattat.<version>.nupkg"
rm -rf "$folder"
mkdir -p "$folder"
HATTAT_FORBIDDEN_PATTERNS=$harmless run bash "$checker" "$folder"
check "and an empty folder is" 2 "one Toykhan.Hattat.<version>.nupkg"
rm -rf "$folder"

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
    exit 1 # as a "dotnet" that the signal stopped too (Ctrl-C reaches both)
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
        check_absent "after $signal no failure of a framework is reported ($shell)" "FAILED on"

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

# ---- the licenses of the dependencies of the two projects --------------------------------------------------------------------

# tools/check-licenses.sh reads obj/project.assets.json of both projects. The cases run a copy of it in a tree that this script makes: the scripts
# and the two lists, the assets files of the two projects, and a cache of packages with a nuspec each. A project that the reports depend on is a
# library of the assets with "type": "project", and it is not a package.
lic="$work/lic"
lic_cache="$work/lic-cache"

# write_assets <file> <entries>: an assets file with a library and a direct dependency for each entry, "<id> <version> <package or project>" in a line.
write_assets() {
    local file=$1 entries=$2 id version type count=0 total n
    mkdir -p "$(dirname "$file")"
    total=$(printf '%s\n' "$entries" | grep -c .)
    {
        printf '{\n  "version": 3,\n  "libraries": {\n'
        n=0
        while read -r id version type; do
            [ -n "$id" ] || continue
            n=$((n + 1))
            printf '    "%s/%s": {\n      "type": "%s",\n      "path": "%s/%s"\n    }' "$id" "$version" "$type" "$id" "$version"
            if [ "$n" -lt "$total" ]; then printf ','; fi
            printf '\n'
        done <<EOT
$entries
EOT
        printf '  },\n  "projectFileDependencyGroups": {\n    "net10.0": [\n'
        n=0
        while read -r id version type; do
            [ -n "$id" ] || continue
            n=$((n + 1))
            printf '      "%s >= %s"' "$id" "$version"
            if [ "$n" -lt "$total" ]; then printf ','; fi
            printf '\n'
        done <<EOT
$entries
EOT
        printf '    ]\n  }\n}\n'
    } > "$file"
}

# write_cache <id> <version> <license expression>: the nuspec of a package in the cache.
write_cache() {
    local lower
    lower=$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')
    mkdir -p "$lic_cache/$lower/$2"
    printf '<package><metadata><id>%s</id><license type="expression">%s</license></metadata></package>\n' "$1" "$3" > "$lic_cache/$lower/$2/$lower.nuspec"
}

rm -rf "$lic" "$lic_cache"
mkdir -p "$lic/tools"
cp "$root/tools/check-licenses.sh" "$root/tools/allowed-packages.txt" "$root/tools/build-only-packages.txt" "$lic/tools/"
for id in HarfBuzzSharp HarfBuzzSharp.NativeAssets.Linux SkiaSharp SkiaSharp.NativeAssets.Linux.NoDependencies; do
    write_cache "$id" 1.0.0 MIT
done
write_cache SkiaSharp 2.0.0 Apache-2.0

library_tools=$'Nerdbank.GitVersioning 3.0.0 package\nMicrosoft.CodeAnalysis.PublicApiAnalyzers 3.0.0 package'
library_entries=$'HarfBuzzSharp 1.0.0 package\nHarfBuzzSharp.NativeAssets.Linux 1.0.0 package\nSkiaSharp 1.0.0 package\nSkiaSharp.NativeAssets.Linux.NoDependencies 1.0.0 package'$'\n'"$library_tools"
reports_entries="$library_tools"$'\nToykhan.Hattat 1.0.0 project'

# case_licenses <description> <expected exit code> [text that the output must contain]: the script on the assets files as they are now.
case_licenses() {
    NUGET_PACKAGES="$lic_cache" run bash "$lic/tools/check-licenses.sh"
    check "$@"
}

write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_entries"
write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"
case_licenses "the licenses of the library and of the reports pass: the reference of the reports to the library is a project and not a package" 0

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$library_tools"$'\nToykhan.Hattat 1.0.0 package'
case_licenses "a package that has the id of the library is a package, and is not listed" 1 "Toykhan.Hattat is not listed in tools/allowed-packages.txt (Toykhan.Hattat.Reports)"

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"$'\nSome.Other.Package 1.0.0 package'
case_licenses "a package of the reports that is in neither list is found, with the project" 1 "Some.Other.Package is not listed in tools/allowed-packages.txt (Toykhan.Hattat.Reports)"

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"$'\nSome.Other.Project 1.0.0 project'
case_licenses "any project of the repository that the reports depend on is not looked at" 0

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$library_tools"$'\nToykhan.Hattat 1.0.0 project\nSkiaSharp 2.0.0 package'
case_licenses "a package of the reports that is listed but is not MIT is found, with the project" 1 "SkiaSharp 2.0.0 does not declare the MIT license expression (Toykhan.Hattat.Reports)"

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"
write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_entries"$'\nSome.Other.Package 1.0.0 package'
case_licenses "a package of the library that is in neither list is found, with the project" 1 "Some.Other.Package is not listed in tools/allowed-packages.txt (Toykhan.Hattat)"

# with_framework_references <assets file> <name>...: the assets file with the references to the frameworks of the names, as the tool of NuGet writes them.
with_framework_references() {
    local file=$1 name block=
    shift
    for name in "$@"; do
        block="$block        \"$name\": {\n          \"privateAssets\": \"all\"\n        },\n"
    done
    sed -i "s|^  \"projectFileDependencyGroups\": {|  \"project\": {\n    \"frameworks\": {\n      \"net10.0\": {\n      \"frameworkReferences\": {\n${block%,\\n}\n      }\n      }\n    }\n  },\n  \"projectFileDependencyGroups\": {|" "$file"
}

write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_entries"
with_framework_references "$lic/src/Toykhan.Hattat/obj/project.assets.json" Microsoft.NETCore.App
case_licenses "the base framework of the target is the one reference to a framework that is expected" 0

with_framework_references "$lic/src/Toykhan.Hattat/obj/project.assets.json" Microsoft.NETCore.App Microsoft.AspNetCore.App
case_licenses "a library that has a reference to a shared framework is found, with the project" 1 "the project has a reference to the framework Microsoft.AspNetCore.App"

write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"
with_framework_references "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" Microsoft.WindowsDesktop.App
write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_entries"
case_licenses "the reports that have a reference to a shared framework are found, with the project" 1 "the framework Microsoft.WindowsDesktop.App: it may depend on packages that are listed and on nothing else (Toykhan.Hattat.Reports)"
write_assets "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json" "$reports_entries"

write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_tools"
case_licenses "a library that has no runtime dependency means that the list is wrong, even if the reports have none either" 2 "no runtime dependency was checked"

write_assets "$lic/src/Toykhan.Hattat/obj/project.assets.json" "$library_entries"
rm "$lic/src/Toykhan.Hattat.Reports/obj/project.assets.json"
case_licenses "the assets of the reports that are not there are not a clean result" 2 "Toykhan.Hattat.Reports/obj/project.assets.json not found"

if grep -q 'Toykhan' "$root/tools/build-only-packages.txt"; then
    echo "FAIL  tools/build-only-packages.txt names a project of the repository: a reference to a project is told by the assets file, not by a list"
    failures=$((failures + 1))
else
    echo "ok    a project of the repository is not in the list of the build tools"
fi

# ---- the smoke test takes the two packages from the folder ------------------------------------------------------------------

# A fake dotnet that copies the folder of the smoke test (the feed, with the packages that were copied to it, and the project) to a place that the
# case can read, since the script removes it when it ends. What the project and its sources say is what the case reads.
snapshot_dotnet="$work/snapshot-dotnet"
mkdir -p "$snapshot_dotnet"
cat > "$snapshot_dotnet/dotnet" <<'EOF'
#!/bin/sh
rm -rf "$SNAPSHOT"
cp -R "$PWD/.." "$SNAPSHOT"
exit 0
EOF
chmod +x "$snapshot_dotnet/dotnet"

# smoke_case <folder> [<target framework>...]: runs the smoke test on a folder, with a snapshot of what it made in $work/snapshot.
smoke_case() {
    local folder=$1
    shift
    rm -rf "$work/snapshot"
    PATH="$snapshot_dotnet:$PATH" SNAPSHOT="$work/snapshot" SMOKE_FONT="$work/smoke-font.ttf" run sh "$smoke" "$folder" "$@"
}

smoke_folder="$work/smoke-both"
rm -rf "$smoke_folder"
mkdir -p "$smoke_folder"
printf 'a package\n' > "$smoke_folder/Toykhan.Hattat.0.3.0-alpha.1.g0123abc.nupkg"
printf 'a package of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.1.g0123abc.nupkg"
printf 'symbols\n' > "$smoke_folder/Toykhan.Hattat.0.3.0-alpha.1.g0123abc.snupkg"
printf 'symbols of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.1.g0123abc.snupkg"

smoke_case "$smoke_folder" net10.0
check "the smoke test of a folder with the two packages runs" 0 "smoke-test-package: ok"
if [ -f "$work/snapshot/feed/Toykhan.Hattat.0.3.0-alpha.1.g0123abc.nupkg" ] && [ -f "$work/snapshot/feed/Toykhan.Hattat.Reports.0.3.0-alpha.1.g0123abc.nupkg" ]; then
    echo "ok    both packages are in the local source"
else
    echo "FAIL  the local source of the smoke test does not have both packages: $(ls "$work/snapshot/feed" 2> /dev/null | tr '\n' ' ')"
    failures=$((failures + 1))
fi
if [ "$(ls "$work/snapshot/feed" 2> /dev/null | wc -l | tr -d ' ')" -eq 2 ]; then
    echo "ok    and nothing else is in it (the symbols packages are not)"
else
    echo "FAIL  the local source has more than the two packages: $(ls "$work/snapshot/feed" 2> /dev/null | tr '\n' ' ')"
    failures=$((failures + 1))
fi
if grep -q 'PackageReference Include="Toykhan.Hattat.Reports" Version="\[0.3.0-alpha.1.g0123abc\]"' "$work/snapshot/app/smoke.csproj" \
    && grep -q 'PackageReference Include="Toykhan.Hattat" Version="\[0.3.0-alpha.1.g0123abc\]"' "$work/snapshot/app/smoke.csproj"; then
    echo "ok    the project takes both packages, each by its exact version"
else
    echo "FAIL  the project does not take both packages by their exact version:"
    sed 's/^/      /' "$work/snapshot/app/smoke.csproj" 2> /dev/null
    failures=$((failures + 1))
fi
if grep -q 'pattern="Toykhan.Hattat\*"' "$work/snapshot/app/NuGet.Config" && ! grep -q 'pattern="Toykhan.Hattat" ' "$work/snapshot/app/NuGet.Config"; then
    echo "ok    the packages of the local source are named by Toykhan.Hattat*, which is both"
else
    echo "FAIL  the local source is not mapped to Toykhan.Hattat*:"
    sed 's/^/      /' "$work/snapshot/app/NuGet.Config" 2> /dev/null
    failures=$((failures + 1))
fi
if [ "$(grep -c '<add key=' "$work/snapshot/app/NuGet.Config")" -eq 2 ] && grep -q 'pattern="\*"' "$work/snapshot/app/NuGet.Config"; then
    echo "ok    there are two sources, the folder and nuget.org, and the rest comes from nuget.org"
else
    echo "FAIL  the sources of the smoke test are not the folder and nuget.org alone:"
    sed 's/^/      /' "$work/snapshot/app/NuGet.Config" 2> /dev/null
    failures=$((failures + 1))
fi
if grep -q 'typeof(ReportTemplate)' "$work/snapshot/app/ReportsCheck.cs"; then
    echo "ok    the program loads the type of the reports"
else
    echo "FAIL  the program does not load typeof(ReportTemplate)"
    failures=$((failures + 1))
fi
if grep -q 'Report.Render(' "$work/snapshot/app/ReportsCheck.cs" && grep -q 'PdfDocument.Open(' "$work/snapshot/app/ReportsCheck.cs"; then
    echo "ok    and it makes a report and reads the text of its PDF file back"
else
    echo "FAIL  the program does not make a report and read its PDF file back"
    failures=$((failures + 1))
fi
if grep -Eq 'PackageReference Include="PdfPig" Version="\[[0-9][^]]*\]"' "$work/snapshot/app/smoke.csproj" \
    && [ "$(grep -c 'PackageReference' "$work/snapshot/app/smoke.csproj")" -eq 3 ]; then
    echo "ok    the project has the reader of PDF files besides the two packages, by an exact version"
else
    echo "FAIL  the project does not have the reader of PDF files by an exact version, and nothing else:"
    sed 's/^/      /' "$work/snapshot/app/smoke.csproj" 2> /dev/null
    failures=$((failures + 1))
fi

# The package of the library alone, as before: no reference to the reports.
smoke_case "$work/smoke-feed" net10.0
check "a folder with the package of the library alone is tried as before" 0 "smoke-test-package: ok"
if grep -q 'Toykhan.Hattat.Reports' "$work/snapshot/app/smoke.csproj" "$work/snapshot/app/ReportsCheck.cs"; then
    echo "FAIL  the project that tries the library alone mentions the reports"
    failures=$((failures + 1))
else
    echo "ok    and then the project has no reference to the reports"
fi
if grep -q 'PdfPig' "$work/snapshot/app/smoke.csproj" "$work/snapshot/app/ReportsCheck.cs"; then
    echo "FAIL  the project that tries the library alone has the reader of PDF files"
    failures=$((failures + 1))
else
    echo "ok    and it has no reader of PDF files, which only the report needs"
fi

rm -rf "$smoke_folder"
mkdir -p "$smoke_folder"
printf 'a package of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.1.nupkg"
smoke_case "$smoke_folder" net10.0
check "a folder with the package of the reports alone is a usage error" 2 "there must be one Toykhan.Hattat.<version>.nupkg"

rm -rf "$smoke_folder"
mkdir -p "$smoke_folder"
printf 'a package\n' > "$smoke_folder/Toykhan.Hattat.0.3.0-alpha.1.nupkg"
printf 'a package of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.2.nupkg"
smoke_case "$smoke_folder" net10.0
check "two packages of different versions are a usage error" 2 "are not of one version"

rm -rf "$smoke_folder"
mkdir -p "$smoke_folder"
printf 'a package\n' > "$smoke_folder/Toykhan.Hattat.0.3.0-alpha.1.nupkg"
printf 'a package of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.1.nupkg"
printf 'a package of the reports\n' > "$smoke_folder/Toykhan.Hattat.Reports.0.3.0-alpha.2.nupkg"
smoke_case "$smoke_folder" net10.0
check "two packages of the reports are a usage error" 2 "there must be one Toykhan.Hattat.Reports.<version>.nupkg"
rm -rf "$smoke_folder"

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
