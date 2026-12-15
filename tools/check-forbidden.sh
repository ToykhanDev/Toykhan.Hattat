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
# Matched text is never printed, only where it was found. What this script prints reaches the log of CI, which is public
# while the list is private, so a file name that has a forbidden pattern in it is not printed either: it is told by its place
# in the list of names that was scanned ("entry 3 of the names that 'git ls-files' lists"), which whoever has the list can
# follow to the file. A path that is printed for another reason (the line of a match in a file, a symbolic link whose target
# matched) is printed only when no pattern is in it. Nor is the pattern list printed: when git grep or grep cannot use a
# pattern, it prints the pattern in its error message (git grep: "In '<file>' at 1, '<pattern>': Invalid regular
# expression"; busybox grep: "bad regex '<pattern>'"). So the error output of those tools is thrown away, and a scan that
# fails says only that it could not run, with the tool and the exit status (the list is one possible cause, git another).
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
# the tool and the exit status, and that the scan could not run; it does not say why, because it cannot know: git grep
# exits with 128 for a broken repository as it does for a pattern that is not valid, and a grep that fails for another
# reason gives 2 as well. The patterns are not in it (see the top of this file), and every command that reads the
# pattern list runs with its standard error thrown away (2>/dev/null) for the same reason.
# scan_failed <tool> <exit status>
scan_failed() {
    echo "check-forbidden: the scan could not run: $1 failed with exit status $2. The pattern list may not be valid (every pattern has to be an extended regular expression), or git may have failed; the patterns are never printed." >&2
    exit 2
}

grep_failed() { scan_failed grep "$1"; }

# printable <path>: the path, unless a forbidden pattern is in it or grep cannot tell whether one is. Then a note says that it is not printed
# (the failure of that grep is not reported here: the scans report it). For a path that is printed as the place of something else that was found.
printable() {
    printf '%s\n' "$1" | grep -i -E -q -f "$patterns" > /dev/null 2>&1
    if [ $? -eq 1 ]; then
        printf '%s' "$1"
    else
        printf '(a name with a forbidden pattern; it is not printed)'
    fi
}

# scan_content <fields to keep> <git grep arguments...>
scan_content() {
    keep=$1; shift
    hits=$(git grep -n -i -E -f "$patterns" "$@" 2>/dev/null)
    status=$?
    if [ "$status" -eq 0 ]; then
        # What is kept of each line is "path:line" ("commit:path:line" for a commit), or "Binary file <path> matches" for a binary file.
        printf '%s\n' "$hits" | cut -d: -f"$keep" | while IFS= read -r where; do
            case "$where" in
                *:*) echo "forbidden pattern in content: $(printable "${where%:*}"):${where##*:}" ;;
                *) echo "forbidden pattern in content: $(printable "$where")" ;;
            esac
        done
        found=1
    elif [ "$status" -ne 1 ]; then
        scan_failed "git grep" "$status"
    fi
}

# scan_names <the command that lists the names> reads file names on stdin. A name that has a forbidden pattern is not printed, only its place.
scan_names() {
    hits=$(grep -n -i -E -f "$patterns" 2>/dev/null)
    status=$?
    [ "$status" -le 1 ] || grep_failed "$status"
    if [ -n "$hits" ]; then
        printf '%s\n' "$hits" | cut -d: -f1 | while IFS= read -r entry; do
            echo "forbidden pattern in file name: entry $entry of the names that '$1' lists (the name is not printed)"
        done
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
            echo "forbidden pattern in symbolic link target: $1$(printable "$path")"
            found=1
        fi
    done
}

tab=$(printf '\t')

case "$mode" in
    --staged)
        scan_content 1,2 --cached
        scan_names "git ls-files" < <(git -c core.quotePath=false ls-files)
        scan_links "" < <(git ls-files -s)
        ;;
    --all)
        scan_content 1,2 --untracked
        scan_names "git ls-files --cached --others --exclude-standard" < <(git -c core.quotePath=false ls-files --cached --others --exclude-standard)
        while IFS= read -r path; do
            [ -L "$path" ] || continue
            readlink "$path" | grep -i -E -f "$patterns" > /dev/null 2>&1
            status=$?
            [ "$status" -le 1 ] || grep_failed "$status"
            if [ "$status" -eq 0 ]; then
                echo "forbidden pattern in symbolic link target: $(printable "$path")"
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
            scan_names "git ls-tree -r --name-only $short" < <(git -c core.quotePath=false ls-tree -r --name-only "$commit")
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
