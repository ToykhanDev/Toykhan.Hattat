#!/usr/bin/env bash
# Looks at the workflow file of the CI (.github/workflows/ci.yml) and at the Dockerfile of the Alpine jobs for the rules that those jobs have to
# keep, and shows that each rule is one that the check can break, by breaking a copy of the file in the way that the rule is about. The files are
# read as text (a job is a key of two spaces under "jobs:"; comments are left out), so a check is only as good as the layout of the files; GitHub
# itself parses the YAML, and that is not done here.
#
# The rules:
#   1. Every action is used by the full commit that it was pinned to, with the version in a comment, and every image is pinned by digest.
#   2. The tests of both frameworks run on Alpine (musl): the library is built, and net10.0 and net8.0 are each tested, in an image that has both
#      runtimes, pinned by digest, and the measurements of each framework are printed. The package is tried on both frameworks there as well.
# Prints one "ok"/"FAIL" line per case and exits 1 if any case fails.
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
ci="$root/.github/workflows/ci.yml"
dockerfile="$root/tools/ci/alpine.Dockerfile"

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

failures=0

# job_lines <workflow file> <job>: the lines of a job, without the comments.
job_lines() {
    awk -v job="$2" '
        /^[^ #]/ { in_jobs = ($0 == "jobs:"); current = ""; next }
        in_jobs && /^  [A-Za-z0-9_-]+:[[:space:]]*$/ { current = $1; sub(/:$/, "", current); next }
        in_jobs && current == job { print }
    ' "$1" | grep -v '^[[:space:]]*#'
}

# code_lines <file>: the lines of a file that are not comments.
code_lines() { grep -v '^[[:space:]]*#' "$1"; }

# problems_musl <ci.yml> <Dockerfile>: what is wrong with the jobs that test and try the package on Alpine, one problem a line.
problems_musl() {
    local file=$1 docker=$2 block
    printf '%s\n' "$(job_lines "$file" package-smoke-musl)" | grep -q 'net8.0 net10.0' || echo "package-smoke-musl does not try both frameworks"
    printf '%s\n' "$(job_lines "$file" package-smoke-musl)" | grep -q 'tools/ci/alpine.Dockerfile' || echo "package-smoke-musl does not use the image of tools/ci/alpine.Dockerfile"

    block=$(job_lines "$file" musl)
    printf '%s\n' "$block" | grep -q -E 'dotnet build -c Release$' || echo "musl does not build the library"
    for framework in net10.0 net8.0; do
        printf '%s\n' "$block" | grep -q -E "dotnet test -c Release -f $framework --no-build" || echo "musl does not test $framework"
        printf '%s\n' "$block" | grep -q "bin/Release/$framework/gate-measurements.txt" || echo "musl does not print the measurements of $framework"
    done
    printf '%s\n' "$block" | grep -q 'tools/ci/alpine.Dockerfile' || echo "musl does not make the image of tools/ci/alpine.Dockerfile"
    printf '%s\n' "$block" | grep -q -E 'if: .*steps\.build\.outcome' || echo "musl does not test net8.0 after a failure of the tests of net10.0"

    code_lines "$docker" | grep -q -E '^FROM mcr\.microsoft\.com/dotnet/sdk:10\.0-alpine@sha256:[0-9a-f]{64}$' || echo "the Dockerfile has no SDK of .NET 10 pinned by digest"
    code_lines "$docker" | grep -q -E '^FROM mcr\.microsoft\.com/dotnet/runtime:8\.0-alpine@sha256:[0-9a-f]{64} AS runtime8$' || echo "the Dockerfile has no runtime of .NET 8 pinned by digest"
    code_lines "$docker" | grep -q -E '^COPY --from=runtime8 /usr/share/dotnet/shared/Microsoft\.NETCore\.App ' || echo "the Dockerfile does not take the runtime of .NET 8"
}

# problems_pins <file>...: actions that are not pinned by a commit with a version comment, and images that are not pinned by digest.
problems_pins() {
    local file
    for file in "$@"; do
        code_lines "$file" | grep -E '^[[:space:]]*(-[[:space:]]*)?uses:' | grep -v -E 'uses: [A-Za-z0-9._/-]+@[0-9a-f]{40} # v[0-9]+(\.[0-9]+)*$' | sed "s|^|an action is not pinned by a commit: |"
        code_lines "$file" | grep -E 'mcr\.microsoft\.com/[A-Za-z0-9/._-]+:[A-Za-z0-9._-]+' | grep -v -E '@sha256:[0-9a-f]{64}' | sed "s|^|an image is not pinned by digest: |"
    done
}

# expect <description> <the problems that were found, one a line> <text that the problems must contain, or nothing for none>
expect() {
    local description=$1 found=$2 wanted=${3:-}
    if [ -z "$wanted" ]; then
        if [ -z "$found" ]; then
            echo "ok    $description"
        else
            echo "FAIL  $description"
            printf '%s\n' "$found" | sed 's/^/      /'
            failures=$((failures + 1))
        fi
    elif printf '%s\n' "$found" | grep -q -F -- "$wanted"; then
        echo "ok    $description"
    else
        echo "FAIL  $description (the check did not find: $wanted)"
        printf '%s\n' "${found:-(nothing)}" | sed 's/^/      /'
        failures=$((failures + 1))
    fi
}

# mutate <source file> <copy> <awk program that changes the text>: a copy with a change in it.
mutate() { awk "$3" "$1" > "$2"; }

# ---- the files as they are ------------------------------------------------------------------------------------------------------

expect "the actions and the images of the workflows are pinned" "$(problems_pins "$ci" "$dockerfile")"
expect "the jobs of ci.yml that test and try the package on Alpine keep their rules" "$(problems_musl "$ci" "$dockerfile")"

# ---- a break of each rule is found --------------------------------------------------------------------------------------------------

copy="$work/ci.yml"
image="$work/alpine.Dockerfile"
cp "$dockerfile" "$image"

mutate "$ci" "$copy" '/^  musl:/ { in_job = 1 } /^  pack:/ { in_job = 0 } in_job { gsub(/-f net8\.0/, "-f net10.0") } { print }'
expect "a musl job that does not test net8.0 is found" "$(problems_musl "$copy" "$image")" "musl does not test net8.0"

mutate "$ci" "$copy" '/^  musl:/ { in_job = 1 } /^  pack:/ { in_job = 0 } in_job { gsub(/bin\/Release\/net8\.0\/gate-measurements/, "bin/Release/net10.0/gate-measurements") } { print }'
expect "a musl job that does not print the measurements of net8.0 is found" "$(problems_musl "$copy" "$image")" "musl does not print the measurements of net8.0"

mutate "$ci" "$copy" '/^  package-smoke-musl:/ { in_job = 1 } /^  unicode-tables:/ { in_job = 0 } in_job { gsub(/net8\.0 net10\.0/, "net10.0") } { print }'
expect "an Alpine smoke test of net10.0 only is found" "$(problems_musl "$copy" "$image")" "package-smoke-musl does not try both frameworks"

sed 's|^FROM mcr.microsoft.com/dotnet/runtime:8.0-alpine@sha256:[0-9a-f]*|FROM mcr.microsoft.com/dotnet/runtime:8.0-alpine|' "$dockerfile" > "$image"
expect "an image that is not pinned by digest is found" "$(problems_pins "$image")" "an image is not pinned by digest"
expect "and the Dockerfile without the digest of the runtime is found" "$(problems_musl "$ci" "$image")" "the Dockerfile has no runtime of .NET 8 pinned by digest"
cp "$dockerfile" "$image"

sed -E 's|^( *-? *uses: actions/checkout@)[0-9a-f]{40}|\1main|' "$ci" > "$copy"
expect "an action that is used by a branch and not by a commit is found" "$(problems_pins "$copy")" "an action is not pinned by a commit"

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
