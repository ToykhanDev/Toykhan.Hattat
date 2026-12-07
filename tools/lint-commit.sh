#!/usr/bin/env bash
# Checks a commit message file.
#   header: type(scope): subject   scope optional, at most 72 characters, ASCII only
#   types:  feat fix perf refactor docs test build ci chore
#   no tool attribution lines anywhere in the message
#
# Usage: lint-commit.sh [--stored] [--attribution-only] <message-file>
#   --stored            the message of an existing commit: lines starting with # are content.
#                       Without it the file is one git is still editing, and # lines are comments.
#   --attribution-only  check only the attribution rule (merge commits keep git's own header)
# Exit: 0 ok, 1 rejected, 2 usage error.
set -u

stored=0
attribution_only=0
while [ $# -gt 1 ]; do
    case "$1" in
        --stored) stored=1 ;;
        --attribution-only) attribution_only=1 ;;
        *) break ;;
    esac
    shift
done

if [ $# -ne 1 ] || [ ! -r "$1" ]; then
    echo "usage: lint-commit.sh [--stored] [--attribution-only] <message-file>" >&2
    exit 2
fi

if [ "$stored" -eq 1 ]; then
    message=$(tr -d '\r' < "$1")
else
    message=$(tr -d '\r' < "$1" | grep -v '^#')
fi
header=$(printf '%s\n' "$message" | sed -n '1p')
bad=0

reject() { echo "lint-commit: $1" >&2; bad=1; }

if [ "$attribution_only" -eq 0 ]; then
    if printf '%s' "$header" | LC_ALL=C grep -q '[^ -~]'; then
        reject "the header must be ASCII only"
    fi
    if [ "$(printf '%s' "$header" | LC_ALL=C wc -c)" -gt 72 ]; then
        reject "the header is longer than 72 characters"
    fi
    if ! printf '%s\n' "$header" | grep -E -q '^(feat|fix|perf|refactor|docs|test|build|ci|chore)(\([a-z0-9][a-z0-9-]*\))?: [^ ].*$'; then
        reject "the header must look like 'type(scope): subject' with type one of feat fix perf refactor docs test build ci chore"
    fi
fi
if printf '%s\n' "$message" | grep -i -E -q 'co-authored-by|claude-session|generated with'; then
    reject "attribution lines (Co-Authored-By, Claude-Session, Generated with) are not allowed"
fi

exit "$bad"
