#!/usr/bin/env bash
# Checks the direct runtime dependencies of the library project.
# Each package must be listed in tools/allowed-packages.txt and its .nuspec in the
# NuGet package cache must declare <license type="expression">MIT</license>.
# References marked PrivateAssets="all" are build tools and are not dependencies
# of the published package, so they are skipped.
#
# Run "dotnet restore" first. Exit: 0 ok, 1 violation, 2 cannot check.
set -u

root=$(cd "$(dirname "$0")/.." && pwd)
project="$root/src/Toykhan.Hattat/Toykhan.Hattat.csproj"
versions="$root/Directory.Packages.props"
allowed="$root/tools/allowed-packages.txt"
cache=${NUGET_PACKAGES:-$HOME/.nuget/packages}

for file in "$project" "$versions" "$allowed"; do
    [ -r "$file" ] || { echo "check-licenses: cannot read $file" >&2; exit 2; }
done

packages=$(grep '<PackageReference ' "$project" | grep -v -i 'PrivateAssets="all"' | sed -n 's/.*Include="\([^"]*\)".*/\1/p')
if [ -z "$packages" ]; then
    echo "check-licenses: no package references found in $project" >&2
    exit 2
fi

bad=0
for id in $packages; do
    if ! tr -d '\r' < "$allowed" | grep -q -x -F "$id"; then
        echo "check-licenses: $id is not listed in tools/allowed-packages.txt"
        bad=1
        continue
    fi
    version=$(sed -n "s/.*<PackageVersion Include=\"$id\" Version=\"\([^\"]*\)\".*/\1/p" "$versions")
    if [ -z "$version" ]; then
        echo "check-licenses: $id has no version in Directory.Packages.props"
        bad=1
        continue
    fi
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
done

exit "$bad"
