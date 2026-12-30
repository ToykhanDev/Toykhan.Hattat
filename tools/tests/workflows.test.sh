#!/usr/bin/env bash
# Looks at the workflow files (.github/workflows/ci.yml and release.yml), at the Dockerfile of the Alpine jobs and at version.json for the rules that the
# jobs which build, try and publish the package have to keep, and shows that each rule is one that the check can break, by breaking a copy of the file in the way
# that the rule is about. The files are read as text (a job is a key of two spaces under "jobs:"; comments are left out), so a check is only as
# good as the layout of the files; GitHub itself parses the YAML, and that is not done here.
#
# The rules:
#   1. Every action is used by the full commit that it was pinned to, with the version in a comment, and every image is pinned by digest.
#   2. The package that is tried is the package that was checked: the smoke tests (Linux, Windows, macOS and Alpine) wait for the job "pack",
#      download the artifact that it uploads, and do not pack anything themselves.
#   3. The package that is published is the package that was tested: the job of release.yml that has the environment "nuget" (and so the key) downloads
#      the artifact of the job "verify", checks it against the tag and pushes it; it restores, builds, tests and packs nothing, and the key is
#      in no other job.
#   4. The tests of both frameworks run on Alpine (musl): the library is built, and net10.0 and net8.0 are each tested, in an image that has both
#      runtimes, pinned by digest, and the measurements of each framework are printed.
#   5. Both packages (Toykhan.Hattat and Toykhan.Hattat.Reports) are made, checked and published together: the job pack and the job verify pack both
#      and check both with one call; the job publish pushes the library first and the reports second, each package without its symbols and then its
#      symbols package by a command of its own (a push of a package that the server has already does not send the symbols package beside it), all
#      four with --skip-duplicate (a release that stopped between two of them can be run again), and to nuget.org alone.
#   6. The draft of the release on GitHub: the job that makes it waits for publish, which waits for verify; the token of the workflow only reads and
#      only that job writes; the release is a draft, is made for the tag as it is, and is marked as a prerelease by the flag that is set for a version
#      that has a hyphen and for no other.
#   7. The build does not write to the environment file of the job: version.json has cloudBuild.setVersionVariables false (and does not turn on
#      setAllVariables). Nerdbank.GitVersioning would write its variables to GITHUB_ENV once for each package and framework that is built, and the
#      builds run side by side.
# Prints one "ok"/"FAIL" line per case and exits 1 if any case fails.
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
ci="$root/.github/workflows/ci.yml"
release="$root/.github/workflows/release.yml"
dockerfile="$root/tools/ci/alpine.Dockerfile"
version="$root/version.json"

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

# problems_smoke <ci.yml>: what is wrong with the way the jobs that try the package get it, one problem a line.
problems_smoke() {
    local file=$1 job block
    for job in package-smoke package-smoke-musl; do
        block=$(job_lines "$file" "$job")
        printf '%s\n' "$block" | grep -q -E '^    needs: pack$' || echo "$job does not wait for the job pack"
        printf '%s\n' "$block" | grep -q 'actions/download-artifact@' || echo "$job does not download an artifact"
        printf '%s\n' "$block" | grep -q -E '^          name: packages$' || echo "$job does not download the artifact packages"
        printf '%s\n' "$block" | grep -q 'dotnet pack' && echo "$job packs the library itself"
        printf '%s\n' "$block" | grep -q 'tools/smoke-test-package.sh' || echo "$job does not run the smoke test"
    done
    job_lines "$file" pack | grep -q -E '^          name: packages$' || echo "the job pack does not upload the artifact packages"
    job_lines "$file" pack | grep -q 'actions/upload-artifact@' || echo "the job pack does not upload an artifact"
}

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

# problems_release <release.yml>: what is wrong with the jobs that make and publish the package.
problems_release() {
    local file=$1 publish verify
    publish=$(job_lines "$file" publish)
    verify=$(job_lines "$file" verify)
    printf '%s\n' "$publish" | grep -q -E '^    environment: nuget$' || echo "the job publish is not the one that has the environment nuget"
    printf '%s\n' "$publish" | grep -q 'actions/download-artifact@' || echo "publish does not download an artifact"
    printf '%s\n' "$publish" | grep -q -E '^          name: packages$' || echo "publish does not download the artifact packages"
    printf '%s\n' "$publish" | grep -q 'check-package.sh --tag' || echo "publish does not check the package against the tag"
    printf '%s\n' "$publish" | grep -q 'dotnet nuget push' || echo "publish does not push the package"
    printf '%s\n' "$publish" | grep -q -E 'dotnet (pack|build|restore|test|publish|msbuild|run)' && echo "publish builds or runs something with dotnet, where the key is"
    printf '%s\n' "$publish" | grep -q -E 'nbgv|msbuild|restore' && echo "publish restores or builds"
    printf '%s\n' "$verify" | grep -q 'actions/upload-artifact@' || echo "verify does not upload the package"
    printf '%s\n' "$verify" | grep -q -E '^          name: packages$' || echo "verify does not upload the artifact packages"
    printf '%s\n' "$verify" | grep -q -E 'dotnet pack .*--no-build' || echo "verify does not pack what it built and tested"
    printf '%s\n' "$verify" | grep -q -E 'environment:|NUGET_API_KEY' && echo "verify has the environment or the key"
    local others
    others=$({ job_lines "$file" verify; job_lines "$file" github-release; } | grep -c 'NUGET_API_KEY')
    [ "$others" -eq 0 ] || echo "the key is in a job other than publish"
    printf '%s\n' "$publish" | grep -c 'NUGET_API_KEY' | grep -q -x '[1-9][0-9]*' || echo "publish does not use the key"
}

# problems_both <ci.yml> <release.yml>: what is wrong with the way the two packages are made, checked and published, one problem a line.
problems_both() {
    local ci_file=$1 release_file=$2 pack verify publish pushes first second source
    pack=$(job_lines "$ci_file" pack)
    printf '%s\n' "$pack" | grep -q -E 'dotnet pack src/Toykhan\.Hattat -c Release -o artifacts/packages$' || echo "pack does not pack the library"
    printf '%s\n' "$pack" | grep -q -E 'dotnet pack src/Toykhan\.Hattat\.Reports -c Release -o artifacts/packages$' || echo "pack does not pack the reports"
    printf '%s\n' "$pack" | grep -q -F 'check-package.sh artifacts/packages/Toykhan.Hattat.[0-9]*.nupkg artifacts/packages/Toykhan.Hattat.Reports.[0-9]*.nupkg' \
        || echo "pack does not check both packages in one call"

    verify=$(job_lines "$release_file" verify)
    printf '%s\n' "$verify" | grep -q -E 'dotnet pack src/Toykhan\.Hattat -c Release --no-build -o artifacts/packages$' || echo "verify does not pack the library"
    printf '%s\n' "$verify" | grep -q -E 'dotnet pack src/Toykhan\.Hattat\.Reports -c Release --no-build -o artifacts/packages$' || echo "verify does not pack the reports"
    printf '%s\n' "$verify" | grep -q -F 'check-package.sh --tag "$GITHUB_REF_NAME" artifacts/packages/Toykhan.Hattat.[0-9]*.nupkg artifacts/packages/Toykhan.Hattat.Reports.[0-9]*.nupkg' \
        || echo "verify does not check both packages against the tag in one call"

    publish=$(job_lines "$release_file" publish)
    printf '%s\n' "$publish" | grep -q -F 'check-package.sh --tag "$GITHUB_REF_NAME" artifacts/packages/Toykhan.Hattat.[0-9]*.nupkg artifacts/packages/Toykhan.Hattat.Reports.[0-9]*.nupkg' \
        || echo "publish does not check both packages against the tag in one call"
    pushes=$(printf '%s\n' "$publish" | grep 'dotnet nuget push')
    [ "$(printf '%s\n' "$pushes" | grep -c .)" -eq 4 ] || echo "publish does not push exactly the two packages and their two symbols packages"
    # Each of the four pushes by the file that it pushes: the number of the line (in the pushes) of each, 0 when it is not there.
    local library_package library_symbols reports_package reports_symbols name var line
    for name in library_package:Toykhan.Hattat.[0-9]*.nupkg library_symbols:Toykhan.Hattat.[0-9]*.snupkg \
        reports_package:Toykhan.Hattat.Reports.[0-9]*.nupkg reports_symbols:Toykhan.Hattat.Reports.[0-9]*.snupkg; do
        var=${name%%:*}
        line=$(printf '%s\n' "$pushes" | grep -n -F -- "artifacts/packages/${name#*:}" | head -n 1 | cut -d: -f1)
        printf -v "$var" '%s' "${line:-0}"
    done
    [ "$library_package" -ne 0 ] || echo "publish does not push the library"
    [ "$library_symbols" -ne 0 ] || echo "publish does not push the symbols of the library"
    [ "$reports_package" -ne 0 ] || echo "publish does not push the reports"
    [ "$reports_symbols" -ne 0 ] || echo "publish does not push the symbols of the reports"
    if [ "$library_package" -ne 0 ] && [ "$reports_package" -ne 0 ] && [ "$library_package" -gt "$reports_package" ]; then
        echo "publish does not push the library first"
    fi
    if [ "$library_package" -ne 0 ] && [ "$library_symbols" -ne 0 ] && [ "$library_symbols" -lt "$library_package" ]; then
        echo "publish pushes the symbols of the library before the library"
    fi
    if [ "$reports_package" -ne 0 ] && [ "$reports_symbols" -ne 0 ] && [ "$reports_symbols" -lt "$reports_package" ]; then
        echo "publish pushes the symbols of the reports before the reports"
    fi
    for name in library_package:the\ library library_symbols:the\ symbols\ of\ the\ library reports_package:the\ reports reports_symbols:the\ symbols\ of\ the\ reports; do
        var=${name%%:*}
        line=${!var}
        [ "$line" -ne 0 ] || continue
        printf '%s\n' "$pushes" | sed -n "${line}p" | grep -q -F -- '--skip-duplicate' || echo "publish does not skip a duplicate of ${name#*:}"
    done
    # The package is pushed without its symbols, which are pushed by the command that follows: the symbols that the push of a package would send
    # are not sent when the server answers that the package is there.
    for var in library_package reports_package; do
        line=${!var}
        [ "$line" -ne 0 ] || continue
        printf '%s\n' "$pushes" | sed -n "${line}p" | grep -q -F -- '--no-symbols' || echo "the push of the ${var%_package} sends its symbols with the package"
    done
    printf '%s\n' "$publish" | grep -c 'NUGET_API_KEY' | grep -q -x '[1-9][0-9]*' || echo "publish does not use the key"
    for source in $({ code_lines "$ci_file"; code_lines "$release_file"; } | grep -o -E -- '--source [^ ]+' | cut -d' ' -f2); do
        [ "$source" = "https://api.nuget.org/v3/index.json" ] || echo "a package is pushed to a source other than nuget.org"
    done
}

# problems_github_release <release.yml>: what is wrong with the order of the jobs of the release, the permissions of the token and the draft of the release on
# GitHub (which is marked as a prerelease for a version that has a hyphen and for no other), one problem a line.
problems_github_release() {
    local file=$1 job gh sets
    printf '%s\n' "$(job_lines "$file" publish)" | grep -q -E '^    needs: verify$' || echo "publish does not wait for verify"
    printf '%s\n' "$(job_lines "$file" github-release)" | grep -q -E '^    needs: publish$' || echo "github-release does not wait for publish"
    # The token may read and no more, except in the job that makes the draft of the release.
    code_lines "$file" | awk '/^permissions:/ { in_block = 1; next } /^[^ ]/ { in_block = 0 } in_block { print }' | grep -q -x '  contents: read' \
        || echo "the permissions of the workflow are not contents: read"
    code_lines "$file" | awk '/^permissions:/ { in_block = 1; next } /^[^ ]/ { in_block = 0 } in_block { print }' | grep -q -E ': write' \
        && echo "the permissions of the workflow give a right to write"
    { job_lines "$file" verify; job_lines "$file" publish; } | grep -q -E 'permissions:|: write' && echo "verify or publish has permissions of its own"
    job=$(job_lines "$file" github-release)
    printf '%s\n' "$job" | grep -q -x '      contents: write' || echo "github-release cannot write the contents to make the release"
    gh=$(printf '%s\n' "$job" | grep 'gh release create')
    [ -n "$gh" ] || echo "github-release does not make the release with gh release create"
    printf '%s\n' "$gh" | grep -q -F -- ' --draft ' || echo "the release of github-release is not a draft"
    printf '%s\n' "$gh" | grep -q -F -- ' --verify-tag ' || echo "the release of github-release does not verify the tag"
    printf '%s\n' "$gh" | grep -q -F -- '${prerelease:+--prerelease}' || echo "the line of gh release create does not give --prerelease to a prerelease"
    printf '%s\n' "$gh" | sed 's/\${prerelease:+--prerelease}//' | grep -q -F -- '--prerelease' && echo "every release is marked as a prerelease"
    printf '%s\n' "$job" | grep -q -E '^ *prerelease=""$' || echo "the flag --prerelease does not start empty"
    sets=$(printf '%s\n' "$job" | grep -F -- 'prerelease="--prerelease"')
    if [ "$(printf '%s\n' "$sets" | grep -c .)" -ne 1 ] || ! printf '%s\n' "$sets" | grep -q -F 'case "$version" in *-*) prerelease="--prerelease"'; then
        echo "the flag --prerelease is not set for the versions that have a hyphen and no other"
    fi
}

# problems_pins <file>...: actions that are not pinned by a commit with a version comment, and images that are not pinned by digest.
problems_pins() {
    local file
    for file in "$@"; do
        code_lines "$file" | grep -E '^[[:space:]]*(-[[:space:]]*)?uses:' | grep -v -E 'uses: [A-Za-z0-9._/-]+@[0-9a-f]{40} # v[0-9]+(\.[0-9]+)*$' | sed "s|^|an action is not pinned by a commit: |"
        code_lines "$file" | grep -E 'mcr\.microsoft\.com/[A-Za-z0-9/._-]+:[A-Za-z0-9._-]+' | grep -v -E '@sha256:[0-9a-f]{64}' | sed "s|^|an image is not pinned by digest: |"
    done
}

# problems_environment <version.json>: what would make the build write to the environment file of the job, one problem a line. The file is read as
# text, with the spaces and the lines that are only a comment left out; cloudBuild is expected to hold no object before the settings that are looked at.
problems_environment() {
    local text
    text=$(grep -v '^[[:space:]]*//' "$1" | tr -d '[:space:]')
    printf '%s\n' "$text" | grep -q -E '"cloudBuild":\{[^{}]*"setVersionVariables":false[,}]' \
        || echo "version.json does not turn off cloudBuild.setVersionVariables"
    printf '%s\n' "$text" | grep -q -E '"setAllVariables":true' && echo "version.json turns on cloudBuild.setAllVariables"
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

expect "the actions and the images of the workflows are pinned" "$(problems_pins "$ci" "$release" "$dockerfile")"
expect "the jobs of ci.yml that try the package keep their rules" "$(problems_smoke "$ci")"
expect "the jobs of ci.yml that test and try the package on Alpine keep their rules" "$(problems_musl "$ci" "$dockerfile")"
expect "the jobs of release.yml that make and publish the package keep their rules" "$(problems_release "$release")"
expect "the two packages are made, checked and published together" "$(problems_both "$ci" "$release")"
expect "the draft of the release, its jobs and its permissions keep their rules" "$(problems_github_release "$release")"
expect "the build does not write to the environment file of the job" "$(problems_environment "$version")"

# ---- a break of each rule is found --------------------------------------------------------------------------------------------------

copy="$work/ci.yml"
image="$work/alpine.Dockerfile"
cp "$dockerfile" "$image"

# A smoke job that packs for itself: the download is replaced by a pack.
mutate "$ci" "$copy" '/^  package-smoke:/ { in_job = 1 } /^  package-smoke-musl:/ { in_job = 0 } in_job && /uses: actions\/download-artifact@/ { sub(/uses: .*/, "run: dotnet pack src/Toykhan.Hattat -c Release -o artifacts/packages") } { print }'
expect "a smoke job that packs the library itself is found" "$(problems_smoke "$copy")" "package-smoke packs the library itself"

mutate "$ci" "$copy" '/^  package-smoke-musl:/ { in_job = 1 } in_job && /^    needs: pack$/ { next } /^  unicode-tables:/ { in_job = 0 } { print }'
expect "a smoke job that does not wait for the job pack is found" "$(problems_smoke "$copy")" "package-smoke-musl does not wait for the job pack"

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

copy="$work/release.yml"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /run: bash tools\/check-package.sh/ { print "        run: dotnet pack src/Toykhan.Hattat -c Release -o artifacts/packages"; next } { print }'
expect "a publish job that packs the library again is found" "$(problems_release "$copy")" "publish builds or runs something with dotnet"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /uses: actions\/download-artifact@/ { sub(/uses: .*/, "run: echo nothing") } { print }'
expect "a publish job that does not download the package is found" "$(problems_release "$copy")" "publish does not download an artifact"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /check-package.sh --tag/ { next } { print }'
expect "a publish job that does not check the package against the tag is found" "$(problems_release "$copy")" "publish does not check the package against the tag"

mutate "$release" "$copy" '/^  verify:/ { in_job = 1 } /^  publish:/ { in_job = 0 } in_job && /dotnet pack/ { gsub(/ --no-build/, "") } { print }'
expect "a verify job that packs something other than what it tested is found" "$(problems_release "$copy")" "verify does not pack what it built and tested"

mutate "$release" "$copy" '/^  verify:/ { in_job = 1 } /^  publish:/ { in_job = 0 } in_job && /name: Upload the package/ { print "      - name: Key"; print "        env:"; print "          NUGET_API_KEY: ${{ secrets.NUGET_API_KEY }}"; print "        run: echo key" } { print }'
expect "the key in a job other than publish is found" "$(problems_release "$copy")" "the key is in a job other than publish"

# ---- the two packages: a break of each rule is found --------------------------------------------------------------------------------

copy="$work/ci.yml"
mutate "$ci" "$copy" '/^  pack:/ { in_job = 1 } /^  package-smoke:/ { in_job = 0 } in_job && /dotnet pack src\/Toykhan.Hattat.Reports/ { next } { print }'
expect "a pack job that does not pack the reports is found" "$(problems_both "$copy" "$release")" "pack does not pack the reports"

mutate "$ci" "$copy" '/^  pack:/ { in_job = 1 } /^  package-smoke:/ { in_job = 0 } in_job && /dotnet pack src\/Toykhan.Hattat -c/ { next } { print }'
expect "a pack job that does not pack the library is found" "$(problems_both "$copy" "$release")" "pack does not pack the library"

mutate "$ci" "$copy" '/^  pack:/ { in_job = 1 } /^  package-smoke:/ { in_job = 0 } in_job && /check-package.sh/ { sub(/ artifacts\/packages\/Toykhan.Hattat.Reports.\[0-9\]\*.nupkg/, "") } { print }'
expect "a pack job that checks the library alone is found" "$(problems_both "$copy" "$release")" "pack does not check both packages in one call"

copy="$work/release.yml"
mutate "$release" "$copy" '/^  verify:/ { in_job = 1 } /^  publish:/ { in_job = 0 } in_job && /dotnet pack src\/Toykhan.Hattat.Reports/ { next } { print }'
expect "a verify job that does not pack the reports is found" "$(problems_both "$ci" "$copy")" "verify does not pack the reports"

mutate "$release" "$copy" '/^  verify:/ { in_job = 1 } /^  publish:/ { in_job = 0 } in_job && /check-package.sh --tag/ { sub(/ artifacts\/packages\/Toykhan.Hattat.Reports.\[0-9\]\*.nupkg/, "") } { print }'
expect "a verify job that checks the library alone is found" "$(problems_both "$ci" "$copy")" "verify does not check both packages against the tag in one call"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /check-package.sh --tag/ { sub(/ artifacts\/packages\/Toykhan.Hattat.Reports.\[0-9\]\*.nupkg/, "") } { print }'
expect "a publish job that checks the library alone is found" "$(problems_both "$ci" "$copy")" "publish does not check both packages against the tag in one call"

# The awk programs below find the four pushes of the job publish by what each pushes: the library (Toykhan.Hattat.[0-9]*.nupkg), its symbols
# (.snupkg), the reports and their symbols.
publish_in='/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 }'
library_package='/dotnet nuget push/ && /Toykhan\.Hattat\.\[0-9\]\*\.nupkg/'
library_symbols='/dotnet nuget push/ && /Toykhan\.Hattat\.\[0-9\]\*\.snupkg/'
reports_package='/dotnet nuget push/ && /Toykhan\.Hattat\.Reports\.\[0-9\]\*\.nupkg/'
reports_symbols='/dotnet nuget push/ && /Toykhan\.Hattat\.Reports\.\[0-9\]\*\.snupkg/'

mutate "$release" "$copy" "$publish_in in_job && $reports_package { next } in_job && $reports_symbols { next } { print }"
expect "a publish job that pushes the library alone is found" "$(problems_both "$ci" "$copy")" "publish does not push the reports"

mutate "$release" "$copy" "$publish_in in_job && $library_symbols { next } { print }"
expect "a publish job that does not push the symbols of the library is found" "$(problems_both "$ci" "$copy")" "publish does not push the symbols of the library"

mutate "$release" "$copy" "$publish_in in_job && $reports_symbols { next } { print }"
expect "a publish job that does not push the symbols of the reports is found" "$(problems_both "$ci" "$copy")" "publish does not push the symbols of the reports"

mutate "$release" "$copy" "$publish_in in_job && /dotnet nuget push/ { pushes++; if (pushes <= 2) sub(/Toykhan\\.Hattat\\.\\[0-9\\]\\*/, \"Toykhan.Hattat.Reports.[0-9]*\"); else sub(/Toykhan\\.Hattat\\.Reports\\.\\[0-9\\]\\*/, \"Toykhan.Hattat.[0-9]*\") } { print }"
expect "a publish job that pushes the reports before the library is found" "$(problems_both "$ci" "$copy")" "publish does not push the library first"

mutate "$release" "$copy" "$publish_in in_job && /dotnet nuget push/ { pushes++; if (pushes == 1) sub(/\\.nupkg/, \".snupkg\"); else if (pushes == 2) sub(/\\.snupkg/, \".nupkg\") } { print }"
expect "a publish job that pushes the symbols of the library before the library is found" "$(problems_both "$ci" "$copy")" "publish pushes the symbols of the library before the library"

mutate "$release" "$copy" "$publish_in in_job && /dotnet nuget push/ { pushes++; if (pushes == 3) sub(/\\.nupkg/, \".snupkg\"); else if (pushes == 4) sub(/\\.snupkg/, \".nupkg\") } { print }"
expect "a publish job that pushes the symbols of the reports before the reports is found" "$(problems_both "$ci" "$copy")" "publish pushes the symbols of the reports before the reports"

mutate "$release" "$copy" "$publish_in in_job && $reports_package { sub(/ --skip-duplicate/, \"\") } { print }"
expect "a push of the reports that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the reports"

mutate "$release" "$copy" "$publish_in in_job && $library_package { sub(/ --skip-duplicate/, \"\") } { print }"
expect "a push of the library that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the library"

mutate "$release" "$copy" "$publish_in in_job && $library_symbols { sub(/ --skip-duplicate/, \"\") } { print }"
expect "a push of the symbols of the library that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the symbols of the library"

mutate "$release" "$copy" "$publish_in in_job && $reports_symbols { sub(/ --skip-duplicate/, \"\") } { print }"
expect "a push of the symbols of the reports that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the symbols of the reports"

mutate "$release" "$copy" "$publish_in in_job && $library_package { sub(/ --no-symbols/, \"\") } { print }"
expect "a push of the library that sends its symbols with it is found" "$(problems_both "$ci" "$copy")" "the push of the library sends its symbols with the package"

mutate "$release" "$copy" "$publish_in in_job && $reports_package { sub(/ --no-symbols/, \"\") } { print }"
expect "a push of the reports that sends its symbols with it is found" "$(problems_both "$ci" "$copy")" "the push of the reports sends its symbols with the package"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ && /Toykhan.Hattat.Reports/ { sub(/https:\/\/api.nuget.org\/v3\/index.json/, "https://packages.example.invalid/v3/index.json") } { print }'
expect "a push to a source other than nuget.org is found" "$(problems_both "$ci" "$copy")" "a package is pushed to a source other than nuget.org"

# ---- the draft of the release, its order and its permissions: a break of each rule is found ---------------------------------------------

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job { gsub(/ \$\{prerelease:\+--prerelease\}/, "") } { print }'
expect "a draft that is not given --prerelease for a prerelease is found" "$(problems_github_release "$copy")" "does not give --prerelease to a prerelease"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job { gsub(/\$\{prerelease:\+--prerelease\}/, "--prerelease") } { print }'
expect "a draft of every release marked as a prerelease is found" "$(problems_github_release "$copy")" "every release is marked as a prerelease"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job && /case "\$version" in/ { print "          prerelease=\"--prerelease\""; next } { print }'
expect "a flag that is set for a version that has no hyphen is found" "$(problems_github_release "$copy")" "the flag --prerelease is not set for the versions that have a hyphen and no other"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job && /prerelease=""/ { print "          prerelease=\"--prerelease\""; next } { print }'
expect "a flag that does not start empty is found" "$(problems_github_release "$copy")" "the flag --prerelease does not start empty"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job { gsub(/ --draft/, "") } { print }'
expect "a release that is not a draft is found" "$(problems_github_release "$copy")" "the release of github-release is not a draft"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job { gsub(/ --verify-tag/, "") } { print }'
expect "a release that does not verify the tag is found" "$(problems_github_release "$copy")" "the release of github-release does not verify the tag"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /^    needs: verify$/ { next } { print }'
expect "a publish job that does not wait for verify is found" "$(problems_github_release "$copy")" "publish does not wait for verify"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job && /^    needs: publish$/ { print "    needs: verify"; next } { print }'
expect "a draft that waits for verify and not for publish is found" "$(problems_github_release "$copy")" "github-release does not wait for publish"

mutate "$release" "$copy" '/^permissions:/ { in_block = 1; print; next } in_block && /contents: read/ { sub(/read/, "write"); in_block = 0 } { print }'
expect "a token of the workflow that may write is found" "$(problems_github_release "$copy")" "the permissions of the workflow give a right to write"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /^    environment: nuget$/ { print; print "    permissions:"; print "      contents: write"; next } { print }'
expect "a publish job that may write the contents is found" "$(problems_github_release "$copy")" "verify or publish has permissions of its own"

# ---- the environment file of the job: a break of the rule is found ----------------------------------------------------------------------

copy="$work/version.json"

mutate "$version" "$copy" '/"setVersionVariables"/ { next } { print }'
expect "a version.json without setVersionVariables is found" "$(problems_environment "$copy")" "does not turn off cloudBuild.setVersionVariables"

mutate "$version" "$copy" '/"setVersionVariables"/ { sub(/false/, "true") } { print }'
expect "a version.json that sets the version variables is found" "$(problems_environment "$copy")" "does not turn off cloudBuild.setVersionVariables"

mutate "$version" "$copy" '/"setVersionVariables"/ { print "    \"setAllVariables\": true," } { print }'
expect "a version.json that sets all variables is found" "$(problems_environment "$copy")" "turns on cloudBuild.setAllVariables"

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
