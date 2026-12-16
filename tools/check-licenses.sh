#!/usr/bin/env bash
# Checks the direct package dependencies of the two library projects (Toykhan.Hattat and Toykhan.Hattat.Reports), as NuGet resolved them
# (obj/project.assets.json), so that the way a reference is written in the project file, or a reference that arrives through an imported
# props file, makes no difference. A reference to a project of this repository (Reports to Toykhan.Hattat) is not a package and is not looked at:
# the assets file says which are projects ("type": "project"), and a package that has the id of a project is still a package.
#
# Every direct dependency must be listed in one of two files:
#   tools/allowed-packages.txt     runtime dependencies; each must also declare
#                                  <license type="expression">MIT</license> in its .nuspec
#   tools/build-only-packages.txt  build tools that are not dependencies of the published package
#
# Run "dotnet restore" first. Exit: 0 ok, 1 violation, 2 cannot check.
set -u

root=$(cd "$(dirname "$0")/.." && pwd)
library_assets="$root/src/Toykhan.Hattat/obj/project.assets.json"
reports_assets="$root/src/Toykhan.Hattat.Reports/obj/project.assets.json"
allowed="$root/tools/allowed-packages.txt"
build_only="$root/tools/build-only-packages.txt"
cache=${NUGET_PACKAGES:-$HOME/.nuget/packages}

for file in "$allowed" "$build_only"; do
    [ -r "$file" ] || { echo "check-licenses: cannot read $file" >&2; exit 2; }
done
for assets in "$library_assets" "$reports_assets"; do
    if [ ! -r "$assets" ]; then
        echo "check-licenses: $assets not found; run 'dotnet restore' first" >&2
        exit 2
    fi
done

listed() { tr -d '\r' < "$1" | grep -q -x -F "$2"; }

# projects <assets file>: the ids of the libraries of the file that are projects, one a line. In "libraries" each library is a key of four spaces,
# "<id>/<version>", and its "type" (six spaces) is "package" or "project".
projects() {
    tr -d '\r' < "$1" | awk '
        /^  "libraries": \{/ { in_libraries = 1; next }
        in_libraries && /^  \}/ { in_libraries = 0 }
        in_libraries && /^    "[^"]*": \{/ { key = $0; sub(/^    "/, "", key); sub(/".*/, "", key); sub(/\/.*/, "", key) }
        in_libraries && /^      "type": "project"/ { print key }'
}

bad=0
library_runtime=0

# check_assets <assets file> <name of the project>: the direct package dependencies of one project; the number of runtime ones is in $runtime.
check_assets() {
    local assets=$1 name=$2 dependencies project_ids id version lower nuspec
    runtime=0

    # Direct dependencies appear in projectFileDependencyGroups as "Id >= version".
    dependencies=$(tr -d '\r' < "$assets" | grep -o '"[A-Za-z0-9_.-]* >= [^"]*"' | tr -d '"' | sort -u)
    if [ -z "$dependencies" ]; then
        echo "check-licenses: no direct dependencies found in $assets" >&2
        exit 2
    fi
    project_ids=$(projects "$assets")

    # A reference to a shared framework (Microsoft.AspNetCore.App, say) is not a package and is not in the lists, and a package that has one makes
    # a project that uses it need that framework. The base framework of the target (Microsoft.NETCore.App) is the only one that is expected.
    for id in $(tr -d '\r' < "$assets" | awk '
        /"frameworkReferences": *\{/ { inside = 1; depth = 1; next }
        inside {
            if ($0 ~ /"[^"]+": *\{/ && depth == 1) { key = $0; sub(/^[^"]*"/, "", key); sub(/".*/, "", key); print key }
            if ($0 ~ /\{/) { depth++ }
            if ($0 ~ /\}/) { depth-- }
            if (depth == 0) { inside = 0 }
        }' | sort -u | grep -v -x 'Microsoft.NETCore.App'); do
        echo "check-licenses: the project has a reference to the framework $id: it may depend on packages that are listed and on nothing else ($name)"
        bad=1
    done

    while read -r id _ version; do
        if printf '%s\n' "$project_ids" | grep -q -x -F "$id"; then
            continue
        fi
        if listed "$build_only" "$id"; then
            continue
        fi
        if ! listed "$allowed" "$id"; then
            echo "check-licenses: $id is not listed in tools/allowed-packages.txt ($name)"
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
            echo "check-licenses: $id $version does not declare the MIT license expression ($name)"
            bad=1
        fi
    done <<EOT
$dependencies
EOT
}

# The library has runtime dependencies, and a list that finds none is wrong. The reports have none of their own: they depend on the library, a project.
check_assets "$library_assets" Toykhan.Hattat
library_runtime=$runtime
check_assets "$reports_assets" Toykhan.Hattat.Reports

if [ "$bad" -eq 0 ] && [ "$library_runtime" -eq 0 ]; then
    echo "check-licenses: no runtime dependency was checked; the dependency list looks wrong" >&2
    exit 2
fi

exit "$bad"
