#!/usr/bin/env bash
# Scans for forbidden patterns (names, domains, local paths, key shapes).
# The pattern list is kept outside the repository on purpose.
#
# Usage: check-forbidden.sh [--staged | --all | --range <a>..<b>]
#   --staged  the index: contents and names of everything about to be committed (default)
#   --all     tracked and untracked (not ignored) files in the working tree
#   --range   every commit in the range: tree contents, file names, message and identity
#
# Pattern source, first one that is set:
#   1. HATTAT_FORBIDDEN_PATTERNS  one extended regular expression per line
#   2. HATTAT_FORBIDDEN_FILE      path of a file with one expression per line
#   3. git config hattat.forbiddenFile
#
# Exit: 0 clean, 1 match found, 2 no pattern source, usage error, or a scan that could not be carried out
# (a pattern that grep cannot use is an error, never a clean result).
# Matched text is never printed, only where it was found. Nor is the pattern list: when git grep or grep cannot use a
# pattern, it prints the pattern in its error message (git grep: "In '<file>' at 1, '<pattern>': Invalid regular
# expression"; busybox grep: "bad regex '<pattern>'"), and what this script prints reaches the log of CI, which is
# public while the list is private. So the error output of those tools is thrown away, and a scan that fails says only
# that it failed, with the exit status.
#
# File names are listed with core.quotePath=false: by default git prints a name with non-ASCII characters
# as "caf\303\251.txt", which no pattern written with the character would match.
set -u

mode=${1:---staged}
range=${2:-}

patterns=$(mktemp)
trap 'rm -f "$patterns"' EXIT

if [ -n "${HATTAT_FORBIDDEN_PATTERNS:-}" ]; then
    printf '%s\n' "$HATTAT_FORBIDDEN_PATTERNS"
else
    file=${HATTAT_FORBIDDEN_FILE:-$(git config --get hattat.forbiddenFile 2>/dev/null)}
    if [ -n "$file" ] && [ -r "$file" ]; then cat "$file"; fi
fi | tr -d '\r' | grep -v '^[[:space:]]*$' > "$patterns"

if [ ! -s "$patterns" ]; then
    echo "check-forbidden: no pattern source. Set HATTAT_FORBIDDEN_PATTERNS, HATTAT_FORBIDDEN_FILE or 'git config hattat.forbiddenFile <path>'." >&2
    exit 2
fi

found=0

# grep exits 0 for a match, 1 for none and above 1 when it failed (a pattern it cannot use, for one). A failure
# must not be read as "no match", or a list that cannot be applied would let everything through. The message names
# the tool and the exit status and nothing else; the patterns are not in it (see the top of this file), and every
# command that reads the pattern list runs with its standard error thrown away (2>/dev/null) for the same reason.
# scan_failed <tool> <exit status>
scan_failed() {
    echo "check-forbidden: $1 failed with exit status $2; the pattern list cannot be applied. Check that every pattern is a valid extended regular expression (the patterns are never printed)." >&2
    exit 2
}

grep_failed() { scan_failed grep "$1"; }

# scan_content <fields to keep> <git grep arguments...>
scan_content() {
    keep=$1; shift
    hits=$(git grep -n -i -E -f "$patterns" "$@" 2>/dev/null)
    status=$?
    if [ "$status" -eq 0 ]; then
        printf '%s\n' "$hits" | cut -d: -f"$keep" | sed 's/^/forbidden pattern in content: /'
        found=1
    elif [ "$status" -ne 1 ]; then
        scan_failed "git grep" "$status"
    fi
}

# scan_names <label> reads file names on stdin
scan_names() {
    hits=$(grep -i -E -f "$patterns" 2>/dev/null)
    status=$?
    [ "$status" -le 1 ] || grep_failed "$status"
    if [ -n "$hits" ]; then
        printf '%s\n' "$hits" | sed "s|^|forbidden pattern in file name: $1|"
        found=1
    fi
}

# scan_links <label> reads "mode type-or-stage sha<TAB>path" lines on stdin (git ls-files -s, git ls-tree -r).
# git grep does not look at the target of a symbolic link, so the targets are checked here.
scan_links() {
    while IFS= read -r line; do
        case "$line" in
            120000\ *) ;;
            *) continue ;;
        esac
        meta=${line%%"$tab"*}
        path=${line#*"$tab"}
        blob=$(printf '%s' "$meta" | awk '{ print ($2 == "blob") ? $3 : $2 }')
        git cat-file -p "$blob" | grep -i -E -f "$patterns" > /dev/null 2>&1
        status=$?
        [ "$status" -le 1 ] || grep_failed "$status"
        if [ "$status" -eq 0 ]; then
            echo "forbidden pattern in symbolic link target: $1$path"
            found=1
        fi
    done
}

tab=$(printf '\t')

case "$mode" in
    --staged)
        scan_content 1,2 --cached
        scan_names "" < <(git -c core.quotePath=false ls-files)
        scan_links "" < <(git ls-files -s)
        ;;
    --all)
        scan_content 1,2 --untracked
        scan_names "" < <(git -c core.quotePath=false ls-files --cached --others --exclude-standard)
        while IFS= read -r path; do
            [ -L "$path" ] || continue
            readlink "$path" | grep -i -E -f "$patterns" > /dev/null 2>&1
            status=$?
            [ "$status" -le 1 ] || grep_failed "$status"
            if [ "$status" -eq 0 ]; then
                echo "forbidden pattern in symbolic link target: $path"
                found=1
            fi
        done < <(git -c core.quotePath=false ls-files --cached --others --exclude-standard)
        ;;
    --range)
        if [ -z "$range" ]; then echo "check-forbidden: --range needs <a>..<b>" >&2; exit 2; fi
        commits=$(git rev-list "$range") || exit 2
        for commit in $commits; do
            short=$(git rev-parse --short "$commit")
            scan_content 1-3 "$commit"
            scan_names "$short:" < <(git -c core.quotePath=false ls-tree -r --name-only "$commit")
            scan_links "$short:" < <(git ls-tree -r "$commit")
            git log -1 --format='%an%n%ae%n%cn%n%ce%n%B' "$commit" | grep -i -E -f "$patterns" > /dev/null 2>&1
            status=$?
            [ "$status" -le 1 ] || grep_failed "$status"
            if [ "$status" -eq 0 ]; then
                echo "forbidden pattern in commit message or identity: $short"
                found=1
            fi
        done
        ;;
    *)
        echo "usage: check-forbidden.sh [--staged | --all | --range <a>..<b>]" >&2
        exit 2
        ;;
esac

exit "$found"
