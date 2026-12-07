#!/usr/bin/env bash
# Checks the direct package dependencies of the library project, as NuGet resolved them
# (obj/project.assets.json), so that the way a reference is written in the project file,
# or a reference that arrives through an imported props file, makes no difference.
#
# Every direct dependency must be listed in one of two files:
#   tools/allowed-packages.txt     runtime dependencies; each must also declare
#                                  <license type="expression">MIT</license> in its .nuspec
#   tools/build-only-packages.txt  build tools that are not dependencies of the published package
#
# Run "dotnet restore" first. Exit: 0 ok, 1 violation, 2 cannot check.
set -u

root=$(cd "$(dirname "$0")/.." && pwd)
assets="$root/src/Toykhan.Hattat/obj/project.assets.json"
allowed="$root/tools/allowed-packages.txt"
build_only="$root/tools/build-only-packages.txt"
cache=${NUGET_PACKAGES:-$HOME/.nuget/packages}

for file in "$allowed" "$build_only"; do
    [ -r "$file" ] || { echo "check-licenses: cannot read $file" >&2; exit 2; }
done
if [ ! -r "$assets" ]; then
    echo "check-licenses: $assets not found; run 'dotnet restore' first" >&2
    exit 2
fi

listed() { tr -d '\r' < "$1" | grep -q -x -F "$2"; }

# Direct dependencies appear in projectFileDependencyGroups as "Id >= version".
dependencies=$(tr -d '\r' < "$assets" | grep -o '"[A-Za-z0-9_.-]* >= [^"]*"' | tr -d '"' | sort -u)
if [ -z "$dependencies" ]; then
    echo "check-licenses: no direct dependencies found in $assets" >&2
    exit 2
fi

bad=0
runtime=0
while read -r id _ version; do
    if listed "$build_only" "$id"; then
        continue
    fi
    if ! listed "$allowed" "$id"; then
        echo "check-licenses: $id is not listed in tools/allowed-packages.txt"
        bad=1
        continue
    fi
    runtime=$((runtime + 1))
    lower=$(printf '%s' "$id" | tr '[:upper:]' '[:lower:]')
    nuspec="$cache/$lower/$version/$lower.nuspec"
    if [ ! -r "$nuspec" ]; then
        echo "check-licenses: $nuspec not found; run 'dotnet restore' first" >&2
        exit 2
    fi
    if ! grep -q '<license type="expression">MIT</license>' "$nuspec"; then
        echo "check-licenses: $id $version does not declare the MIT license expression"
        bad=1
    fi
done <<EOT
$dependencies
EOT

if [ "$bad" -eq 0 ] && [ "$runtime" -eq 0 ]; then
    echo "check-licenses: no runtime dependency was checked; the dependency list looks wrong" >&2
    exit 2
fi

exit "$bad"
