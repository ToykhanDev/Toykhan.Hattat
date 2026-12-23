#!/usr/bin/env bash
# Scans for forbidden patterns (names, domains, local paths, key shapes).
# The pattern list is kept outside the repository on purpose.
#
# Usage: check-forbidden.sh [--staged | --all | --range <a>..<b>]    (from any folder of the repository: the scan is of all of it)
#   --staged  the index: contents and names of everything about to be committed (default)
#   --all     tracked and untracked (not ignored) files in the working tree; a tracked file that .gitignore also matches is read too
#   --range   every commit in the range: tree contents, file names, message and identity
#
# Pattern source, first one that is set:
#   1. HATTAT_FORBIDDEN_PATTERNS  one line of the list in each line
#   2. HATTAT_FORBIDDEN_FILE      path of a file with one line of the list in each line
#   3. git config hattat.forbiddenFile
#
# A line of the list is one of two kinds (blank lines are left out, and so are carriage returns and a byte order mark at the start of the list):
#   <expression>                        an extended regular expression, looked for in everything that a mode scans.
#   tree [!<path> ...] => <expression>  a tree line: the expression is looked for only in the files as they are now, so by --staged
#                                       and --all, and not by --range (the history is not rewritten, and what an old commit has stays
#                                       there). It is looked for in the contents of text files (a binary file is not read), in file
#                                       names and in the targets of symbolic links. Each !<path> leaves a file, or a folder and all that
#                                       is in it, out of that line. A path is from the root of the repository (a leading ./ or / and a
#                                       trailing / are taken off) and is not a glob: * and ? stand for themselves. Words are told apart by
#                                       spaces and tabs, and the first " => " ends the words, so a path has no space in it.
# The case of letters does not matter for the word tree, and a line that begins with it is a tree line, so an expression that is to begin
# with that word is written another way ("[t]ree ..."). A tree line is never skipped for being wrong: one with no " => ", with an empty
# expression (it would match every line), with a word before the arrow that does not begin with !, with an ! and no path, with a path that
# is not from the root ("." and ".." parts), or with an expression that is not valid, stops the scan with exit 2, in every mode. The message
# gives the number of the line in the list, and nothing of what is in it. A list of tree lines alone has nothing for --range to look for, and
# an answer of "clean" would claim that the history was read, so --range stops with exit 2 then. tools/check-package.sh leaves tree lines out.
#
# Exit: 0 clean, 1 match found, 2 no pattern source, usage error, a list that cannot be used, or a scan that could not be carried out
# (a pattern that grep cannot use is an error, never a clean result).
# Matched text is never printed, only where it was found. What this script prints reaches the log of CI, which is public, while
# the list is private, so a file name that has a forbidden pattern in it is not printed either: it is told by its place
# in the list of names that was scanned ("entry 3 of the names that 'git ls-files' lists"), which whoever has the list can
# follow to the file. A path that is printed for another reason (the line of a match in a file, a symbolic link whose target
# matched) is printed only when no pattern is in it (the expression of a tree line is a pattern too). Nor is the pattern list printed:
# when git grep or grep cannot use a pattern, it prints the pattern in its error message (git grep: "In '<file>' at 1, '<pattern>':
# Invalid regular expression"; busybox grep: "bad regex '<pattern>'"). So the error output of those tools is thrown away, and a scan
# that fails says that it could not run, with the tool and the exit status. For git grep it also says whether the list or git was at
# fault (see git_grep_cause); for grep the list is one possible cause and grep another.
#
# File names are listed with core.quotePath=false: by default git prints a name with non-ASCII characters
# as "caf\303\251.txt", which no pattern written with the character would match. The scans of tree lines read the contents with it too,
# as git grep quotes the path of a hit in the same way. The script is written for bash 3.2 (macOS): no mapfile, no associative array,
# and an array that may be empty is expanded as "${list[@]+"${list[@]}"}" under set -u.
set -u

mode=${1:---staged}
range=${2:-}

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

list="$work/list"                   # the list as it was read, without carriage returns: the numbers of its lines are those that a message gives
patterns="$work/patterns"           # the lines that are an expression and nothing else, which are looked for everywhere
printable_patterns="$work/printable" # those, and the expressions of the tree lines: a path that none of them matches may be printed

# The first word of a tree line. A line that begins with it is a tree line, valid or not.
tree_keyword='^[[:space:]]*tree([[:space:]]|$)'

{
    if [ -n "${HATTAT_FORBIDDEN_PATTERNS:-}" ]; then
        printf '%s\n' "$HATTAT_FORBIDDEN_PATTERNS"
    else
        file=${HATTAT_FORBIDDEN_FILE:-$(git config --get hattat.forbiddenFile 2>/dev/null)}
        if [ -n "$file" ] && [ -r "$file" ]; then cat "$file"; printf '\n'; fi
    fi
} | tr -d '\r' | LC_ALL=C sed $'1s/^\xef\xbb\xbf//' > "$list"

# The scan is of the whole repository, whatever folder the script is called from (git grep and git ls-files look at the folder they run in).
# The list is read before this, so that a path to it that is not absolute is from where the script was called. Outside a repository
# nothing is changed, and the scans fail as they did.
top=$(git rev-parse --show-toplevel 2>/dev/null) && cd "$top" || true

# grep -a in the three that read the list: a line that has a byte that is not valid in the locale (UTF-8) would be taken for binary and left out,
# and a tree line that is left out would let everything through. A byte order mark at the start of the list is taken off above for the same reason:
# the first line would not begin with the word tree.
grep -a -v -i -E "$tree_keyword" < "$list" | grep -a -v '^[[:space:]]*$' > "$patterns"

# bad_tree_line <number of the line in the list> <what is wrong with it>: the line is never printed, and nor is any part of it.
bad_tree_line() {
    echo "check-forbidden: line $1 of the pattern list is a tree line that cannot be used: $2. The patterns are never printed." >&2
    exit 2
}

# The tree lines: for the number i, the paths that it leaves out (one in each line) and its expression.
tree_count=0
tree_excludes=()
tree_ere=()

while IFS= read -r entry; do
    number=${entry%%:*}
    line=${entry#*:}
    case "$line" in
        *" => "*) ;;
        *) bad_tree_line "$number" "it has no ' => '" ;;
    esac
    words=${line%% => *}
    ere=${line#* => }
    case "$ere" in
        *[![:space:]]*) ;;
        *) bad_tree_line "$number" "its expression is empty" ;;
    esac

    excludes=""
    first=1
    set -f
    for word in $words; do
        if [ "$first" -eq 1 ]; then first=0; continue; fi # the word tree
        case "$word" in
            '!'*) path=${word#!} ;;
            *) bad_tree_line "$number" "a word before the arrow does not begin with !" ;;
        esac
        path=${path#./}
        path=${path#/}
        while [ "${path%/}" != "$path" ]; do path=${path%/}; done
        case "$path" in
            "") bad_tree_line "$number" "an ! has no path" ;;
            . | .. | ./* | ../* | */. | */.. | */./* | */../*) bad_tree_line "$number" "a path is not from the root of the repository" ;;
        esac
        excludes="$excludes$path"$'\n'
    done
    set +f

    grep -i -E -e "$ere" < /dev/null > /dev/null 2>&1
    [ $? -le 1 ] || bad_tree_line "$number" "its expression is not a valid extended regular expression"

    tree_excludes[$tree_count]=$excludes
    tree_ere[$tree_count]=$ere
    tree_count=$((tree_count + 1))
done < <(grep -a -n -i -E "$tree_keyword" < "$list")

{
    cat "$patterns"
    i=0
    while [ "$i" -lt "$tree_count" ]; do
        printf '%s\n' "${tree_ere[$i]}"
        i=$((i + 1))
    done
} > "$printable_patterns"

# The contents are read once for all the tree lines that leave out the same paths (git grep takes many expressions, and a run is slow
# next to the rest of the scan). What a message says is where a match is, and it does not say which line of the list found it.
group_count=0
group_excludes=()
group_eres=()
i=0
while [ "$i" -lt "$tree_count" ]; do
    g=0
    while [ "$g" -lt "$group_count" ] && [ "${group_excludes[$g]}" != "${tree_excludes[$i]}" ]; do g=$((g + 1)); done
    if [ "$g" -eq "$group_count" ]; then
        group_excludes[$g]=${tree_excludes[$i]}
        group_eres[$g]=""
        group_count=$((group_count + 1))
    fi
    group_eres[$g]="${group_eres[$g]}${tree_ere[$i]}"$'\n'
    i=$((i + 1))
done

if [ ! -s "$patterns" ] && [ "$tree_count" -eq 0 ]; then
    echo "check-forbidden: no pattern source. Set HATTAT_FORBIDDEN_PATTERNS, HATTAT_FORBIDDEN_FILE or 'git config hattat.forbiddenFile <path>'." >&2
    exit 2
fi

if [ "$mode" = --range ] && [ ! -s "$patterns" ]; then
    echo "check-forbidden: --range has nothing to look for: every line of the list is a tree line, and those are for the files as they are (--staged, --all), not for the history. Add a line that is not a tree line, or leave --range out." >&2
    exit 2
fi

found=0

# grep exits 0 for a match, 1 for none and above 1 when it failed (a pattern it cannot use, for one). A failure
# must not be read as "no match", or a list that cannot be applied would let everything through. The message names
# the tool and the exit status, and that the scan could not run. The patterns are not in it (see the top of this file),
# and every command that reads the pattern list runs with its standard error thrown away (2>/dev/null) for the same reason.
# Of grep the message does not say why, because it cannot know. git grep exits with 128 for a broken repository as it does
# for a pattern that is not valid, so what it was is found out by further runs (git_grep_cause). Its own error message is
# not shown for that either: it may name a file, and the log is public.
# scan_failed <tool> <exit status> <why>
scan_failed() {
    echo "check-forbidden: the scan could not run: $1 failed with exit status $2. $3" >&2
    exit 2
}

grep_failed() {
    scan_failed grep "$1" "The pattern list may not be valid (every pattern has to be an extended regular expression), or grep may have failed; the patterns are never printed."
}

# Why git grep failed. It is given the whole list and an empty file that it reads without a repository (--no-index): if that fails, and
# the same with a harmless expression does not, the list has an expression that git grep cannot use; otherwise git itself is what failed.
git_grep_cause() {
    : > "$work/empty"
    (cd "$work" && git grep --no-index -q -i -E -f printable -- empty) > /dev/null 2>&1
    if [ $? -gt 1 ]; then
        (cd "$work" && git grep --no-index -q -E -e x -- empty) > /dev/null 2>&1
        if [ $? -le 1 ]; then
            echo "An expression of the pattern list is one that git grep cannot use (every pattern has to be an extended regular expression); the patterns are never printed."
            return
        fi
    fi
    echo "The failure is git's (the repository, its index, an object or git itself), not the pattern list's; the patterns are never printed."
}

# printable <path>: the path, unless a forbidden pattern is in it or grep cannot tell whether one is. Then a note says that it is not printed
# (the failure of that grep is not reported here: the scans report it). For a path that is printed as the place of something else that was found.
printable() {
    printf '%s\n' "$1" | grep -i -E -q -f "$printable_patterns" > /dev/null 2>&1
    if [ $? -eq 1 ]; then
        printf '%s' "$1"
    else
        printf '(a name with a forbidden pattern; it is not printed)'
    fi
}

# report_content <exit status of git grep> <file that it printed to>
# git grep -z prints "path<NUL>line<NUL>text" for each line that matches ("commit:path" for a commit) and "Binary file <path> matches" for a
# binary file, so that a path that has a colon in it is not told from the line number by its colon (cut -d: did, and printed what it took for it).
report_content() {
    if [ "$1" -eq 0 ]; then
        while IFS= read -r -d '' first || [ -n "$first" ]; do
            # A binary file has no NUL after it: its line, which ends with a newline, is in front of the path of the next hit, or is the whole of
            # the last of the output. A text file that is named like that line has a NUL after its name, and has no newline in it: it is a path.
            while :; do
                case "$first" in
                    "Binary file "*" matches"$'\n'*)
                        where=${first%%$'\n'*}
                        first=${first#*$'\n'}
                        where=${where#Binary file }
                        echo "forbidden pattern in content: $(printable "${where% matches}")"
                        ;;
                    *) break ;;
                esac
            done
            [ -n "$first" ] || continue
            IFS= read -r -d '' number
            IFS= read -r _
            echo "forbidden pattern in content: $(printable "$first"):$number"
        done < "$2"
        found=1
    elif [ "$1" -ne 1 ]; then
        scan_failed "git grep" "$1" "$(git_grep_cause)"
    fi
}

# scan_content <git grep arguments...>
scan_content() {
    git grep -z -n -i -E -f "$patterns" "$@" > "$work/hits" 2>/dev/null
    report_content $? "$work/hits"
}

# scan_names <the command that lists the names> reads file names on stdin. A name that has a forbidden pattern is not printed, only its place.
scan_names() {
    hits=$(grep -a -n -i -E -f "$patterns" 2>/dev/null)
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

# excluded <path> <paths, one in each line>: whether the path is one of them, or is in one that is a folder.
excluded() {
    while IFS= read -r each; do
        [ -n "$each" ] || continue
        case "$1" in
            "$each" | "$each"/*) return 0 ;;
        esac
    done <<EOT
$2
EOT
    return 1
}

# The paths that a tree line leaves out, as the pathspecs that git grep takes: from the root, whatever folder it runs in, and not as globs.
specs=()
exclude_specs() {
    specs=()
    while IFS= read -r each; do
        if [ -n "$each" ]; then specs+=(":(top,exclude,literal)$each"); fi
    done <<EOT
$1
EOT
}

# scan_tree_content <git grep option that says where to look: --cached or --untracked, or "" for the tracked files of the working tree> [path...]
# The files that are text (-I), as they are in the index or in the working tree. Where paths are given (pathspecs from the root), only those are read.
scan_tree_content() {
    place=$1; shift
    include=(.)
    if [ "$#" -gt 0 ]; then include=("$@"); fi
    g=0
    while [ "$g" -lt "$group_count" ]; do
        exclude_specs "${group_excludes[$g]}"
        expressions=()
        while IFS= read -r each; do
            if [ -n "$each" ]; then expressions+=(-e "$each"); fi
        done <<EOT
${group_eres[$g]}
EOT
        git -c core.quotePath=false grep -z -n -I -i -E "${expressions[@]}" ${place:+"$place"} -- "${include[@]}" "${specs[@]+"${specs[@]}"}" > "$work/hits" 2>/dev/null
        report_content $? "$work/hits"
        g=$((g + 1))
    done
}

# scan_tree_names <label> <file with the names, one in each line, from the root of the repository>
# Like scan_names, the place of a name is the number of its line, which is that of the list that the label names.
scan_tree_names() {
    i=0
    while [ "$i" -lt "$tree_count" ]; do
        hits=$(grep -a -n -i -E -e "${tree_ere[$i]}" < "$2" 2>/dev/null)
        status=$?
        [ "$status" -le 1 ] || grep_failed "$status"
        if [ -n "$hits" ]; then
            while IFS= read -r hit; do
                if excluded "${hit#*:}" "${tree_excludes[$i]}"; then continue; fi
                echo "forbidden pattern in file name: entry ${hit%%:*} of the names that '$1' lists (the name is not printed)"
                found=1
            done <<EOT
$hits
EOT
        fi
        i=$((i + 1))
    done
}

# tree_link_target <path of a symbolic link> <its target>: the tree lines that look at the target, which are those that do not leave the link out.
tree_link_target() {
    i=0
    while [ "$i" -lt "$tree_count" ]; do
        if ! excluded "$1" "${tree_excludes[$i]}"; then
            printf '%s\n' "$2" | grep -i -E -q -e "${tree_ere[$i]}" > /dev/null 2>&1
            status=$?
            [ "$status" -le 1 ] || grep_failed "$status"
            if [ "$status" -eq 0 ]; then
                echo "forbidden pattern in symbolic link target: $(printable "$1")"
                found=1
            fi
        fi
        i=$((i + 1))
    done
}

tab=$(printf '\t')

# The tracked files that .gitignore matches too (git add -f): git grep --untracked leaves them out, so --all reads them in a run of their own,
# with their paths as pathspecs.
tracked_ignored=()
read_tracked_ignored() {
    tracked_ignored=()
    while IFS= read -r -d '' each; do
        tracked_ignored+=(":(top,literal)$each")
    done < <(git ls-files -z --cached --ignored --exclude-standard 2>/dev/null)
}

case "$mode" in
    --staged)
        # A list of tree lines alone has no expression for these three, and an empty list would make git grep fail ("no pattern given").
        if [ -s "$patterns" ]; then
            scan_content --cached
            scan_names "git ls-files" < <(git -c core.quotePath=false ls-files)
            scan_links "" < <(git -c core.quotePath=false ls-files -s)
        fi
        if [ "$tree_count" -gt 0 ]; then
            scan_tree_content --cached
            git -c core.quotePath=false ls-files > "$work/names"
            scan_tree_names "git ls-files" "$work/names"
            while IFS= read -r line; do
                case "$line" in
                    120000\ *) ;;
                    *) continue ;;
                esac
                meta=${line%%"$tab"*}
                blob=$(printf '%s' "$meta" | awk '{ print $2 }')
                tree_link_target "${line#*"$tab"}" "$(git cat-file -p "$blob")"
            done < <(git -c core.quotePath=false ls-files -s)
        fi
        ;;
    --all)
        read_tracked_ignored
        if [ -s "$patterns" ]; then
            scan_content --untracked
            if [ "${#tracked_ignored[@]}" -gt 0 ]; then scan_content -- "${tracked_ignored[@]}"; fi
            scan_names "git ls-files --cached --others --exclude-standard" < <(git -c core.quotePath=false ls-files --cached --others --exclude-standard)
            # -z: git quotes a name that has a double quote, a backslash or a tab in it, even with core.quotePath=false,
            # and a quoted name is not a path.
            while IFS= read -r -d '' path; do
                [ -L "$path" ] || continue
                readlink -- "$path" | grep -i -E -f "$patterns" > /dev/null 2>&1
                status=$?
                [ "$status" -le 1 ] || grep_failed "$status"
                if [ "$status" -eq 0 ]; then
                    echo "forbidden pattern in symbolic link target: $(printable "$path")"
                    found=1
                fi
            done < <(git ls-files -z --cached --others --exclude-standard)
        fi
        if [ "$tree_count" -gt 0 ]; then
            scan_tree_content --untracked
            if [ "${#tracked_ignored[@]}" -gt 0 ]; then scan_tree_content "" "${tracked_ignored[@]}"; fi
            git -c core.quotePath=false ls-files --cached --others --exclude-standard > "$work/names"
            scan_tree_names "git ls-files --cached --others --exclude-standard" "$work/names"
            while IFS= read -r -d '' path; do
                [ -L "$path" ] || continue
                tree_link_target "$path" "$(readlink -- "$path")"
            done < <(git ls-files -z --cached --others --exclude-standard)
        fi
        ;;
    --range)
        if [ -z "$range" ]; then echo "check-forbidden: --range needs <a>..<b>" >&2; exit 2; fi
        commits=$(git rev-list "$range") || exit 2
        for commit in $commits; do
            short=$(git rev-parse --short "$commit")
            scan_content "$commit"
            scan_names "git ls-tree -r --name-only $short" < <(git -c core.quotePath=false ls-tree -r --name-only "$commit")
            scan_links "$short:" < <(git -c core.quotePath=false ls-tree -r "$commit")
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
