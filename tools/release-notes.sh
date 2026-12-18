#!/usr/bin/env bash
# Prints the notes of one version from CHANGELOG.md: what is under the heading "## [<version>]" (the date after it, if there
# is one, is part of the heading) up to the next heading of that level, without the heading itself and without the blank
# lines at either end. The release workflow gives the text to the draft of the GitHub release.
#
# Usage: release-notes.sh <version> [<changelog>]    the changelog is CHANGELOG.md at the root of the repository by default
# Exit: 0 notes printed, 1 the version has no section or its section is empty, 2 usage error or the file cannot be read.
set -u

root=$(cd "$(dirname "$0")/.." && pwd)

if [ $# -lt 1 ] || [ $# -gt 2 ]; then
    echo "usage: release-notes.sh <version> [<changelog>]" >&2
    exit 2
fi
version=$1
changelog=${2:-$root/CHANGELOG.md}

if [ ! -r "$changelog" ]; then
    echo "release-notes: cannot read $changelog" >&2
    exit 2
fi

notes=$(tr -d '\r' < "$changelog" | awk -v heading="## [$version]" '
    !found && index($0, heading) == 1 && (length($0) == length(heading) || substr($0, length(heading) + 1, 1) == " ") { found = 1; next }
    found && /^## / { exit }
    found { print }' | sed '/./,$!d')

if [ -z "$notes" ]; then
    echo "release-notes: $changelog has no notes under '## [$version]'" >&2
    exit 1
fi

printf '%s\n' "$notes"
