#!/usr/bin/env bash
# Looks at the workflow files (.github/workflows/ci.yml and release.yml) and at the Dockerfile of the Alpine jobs for the rules that the jobs which
# try and publish the package have to keep, and shows that each rule is one that the check can break, by breaking a copy of the file in the way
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
#      and check both with one call; the job publish pushes the library first and the reports second, each with --skip-duplicate (a release that
#      stopped between the two can be run again), and to nuget.org alone; the GitHub release of a prerelease is marked as one.
# Prints one "ok"/"FAIL" line per case and exits 1 if any case fails.
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
ci="$root/.github/workflows/ci.yml"
release="$root/.github/workflows/release.yml"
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
    if [ "$(printf '%s\n' "$pushes" | grep -c .)" -ne 2 ]; then
        echo "publish does not push two packages"
    else
        first=$(printf '%s\n' "$pushes" | sed -n 1p)
        second=$(printf '%s\n' "$pushes" | sed -n 2p)
        printf '%s\n' "$first" | grep -q -F 'artifacts/packages/Toykhan.Hattat.[0-9]*.nupkg' || echo "publish does not push the library first"
        printf '%s\n' "$second" | grep -q -F 'artifacts/packages/Toykhan.Hattat.Reports.[0-9]*.nupkg' || echo "publish does not push the reports second"
        printf '%s\n' "$first" | grep -q -F -- '--skip-duplicate' || echo "publish does not skip a duplicate of the library"
        printf '%s\n' "$second" | grep -q -F -- '--skip-duplicate' || echo "publish does not skip a duplicate of the reports"
    fi
    printf '%s\n' "$publish" | grep -c 'NUGET_API_KEY' | grep -q -x '[1-9][0-9]*' || echo "publish does not use the key"
    for source in $({ code_lines "$ci_file"; code_lines "$release_file"; } | grep -o -E -- '--source [^ ]+' | cut -d' ' -f2); do
        [ "$source" = "https://api.nuget.org/v3/index.json" ] || echo "a package is pushed to a source other than nuget.org"
    done
    job_lines "$release_file" github-release | grep -q -F -- '--prerelease' || echo "github-release does not mark a prerelease"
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

expect "the actions and the images of the workflows are pinned" "$(problems_pins "$ci" "$release" "$dockerfile")"
expect "the jobs of ci.yml that try the package keep their rules" "$(problems_smoke "$ci")"
expect "the jobs of ci.yml that test and try the package on Alpine keep their rules" "$(problems_musl "$ci" "$dockerfile")"
expect "the jobs of release.yml that make and publish the package keep their rules" "$(problems_release "$release")"
expect "the two packages are made, checked and published together" "$(problems_both "$ci" "$release")"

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

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ && /Toykhan.Hattat.Reports/ { next } { print }'
expect "a publish job that pushes the library alone is found" "$(problems_both "$ci" "$copy")" "publish does not push two packages"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ { pushes++; if (pushes == 1) sub(/Toykhan\.Hattat\.\[0-9\]\*/, "Toykhan.Hattat.Reports.[0-9]*"); else sub(/Toykhan\.Hattat\.Reports\.\[0-9\]\*/, "Toykhan.Hattat.[0-9]*") } { print }'
expect "a publish job that pushes the reports before the library is found" "$(problems_both "$ci" "$copy")" "publish does not push the library first"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ && /Toykhan.Hattat.Reports/ { sub(/ --skip-duplicate/, "") } { print }'
expect "a push of the reports that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the reports"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ && !/Toykhan.Hattat.Reports/ { sub(/ --skip-duplicate/, "") } { print }'
expect "a push of the library that does not skip a duplicate is found" "$(problems_both "$ci" "$copy")" "publish does not skip a duplicate of the library"

mutate "$release" "$copy" '/^  publish:/ { in_job = 1 } /^  github-release:/ { in_job = 0 } in_job && /dotnet nuget push/ && /Toykhan.Hattat.Reports/ { sub(/https:\/\/api.nuget.org\/v3\/index.json/, "https://packages.example.invalid/v3/index.json") } { print }'
expect "a push to a source other than nuget.org is found" "$(problems_both "$ci" "$copy")" "a package is pushed to a source other than nuget.org"

mutate "$release" "$copy" '/^  github-release:/ { in_job = 1 } in_job { gsub(/ \$\{prerelease:\+--prerelease\}/, ""); gsub(/--prerelease/, "") } { print }'
expect "a GitHub release that does not mark a prerelease is found" "$(problems_both "$ci" "$copy")" "github-release does not mark a prerelease"

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
