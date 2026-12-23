#!/usr/bin/env bash
# Enables the repository's git hooks for this clone.
set -u

root=$(git rev-parse --show-toplevel) || exit 1
cd "$root" || exit 1

git config core.hooksPath .githooks
echo "Hooks enabled (core.hooksPath=.githooks)."

email=$(git config user.email 2>/dev/null)
case "$email" in
    ?*@users.noreply.github.com) ;;
    *)
        echo "Commits must use a GitHub noreply address. Set it for this clone:"
        echo "  git config user.name  \"Your Name\""
        echo "  git config user.email \"<id>+<login>@users.noreply.github.com\""
        ;;
esac

if [ -z "${HATTAT_FORBIDDEN_PATTERNS:-}" ] && [ -z "${HATTAT_FORBIDDEN_FILE:-}" ] && [ -z "$(git config --get hattat.forbiddenFile 2>/dev/null)" ]; then
    echo "The pre-commit scan needs a pattern list that lives outside the repository:"
    echo "  git config hattat.forbiddenFile /path/to/your/patterns.txt"
    echo "One extended regular expression per line: anything that must never be committed."
    echo "A line \"tree [!path ...] => expression\" is looked for only in the files as they are now (see the top of tools/check-forbidden.sh)."
fi
