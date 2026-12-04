#!/usr/bin/env bash
# Rejects commits whose author or committer e-mail is not a GitHub noreply
# address, so that no personal or work address enters the public history.
#
# Usage: check-identity.sh [--staged | --range <a>..<b>]
#   --staged  the identity the next commit would use (default)
#   --range   author and committer of every commit in the range
#
# Exit: 0 ok, 1 wrong identity, 2 usage error.
set -u

mode=${1:---staged}
range=${2:-}

is_noreply() {
    case "$1" in
        ?*@users.noreply.github.com) return 0 ;;
        *) return 1 ;;
    esac
}

email_of() {
    # "Name <email> timestamp tz" -> email
    printf '%s\n' "$1" | sed -n 's/^.*<\([^>]*\)>.*$/\1/p'
}

hint="Use your GitHub noreply address: git config user.email \"<id>+<login>@users.noreply.github.com\""

case "$mode" in
    --staged)
        for kind in GIT_AUTHOR_IDENT GIT_COMMITTER_IDENT; do
            ident=$(git var "$kind" 2>/dev/null) || { echo "check-identity: no git identity is configured. $hint" >&2; exit 1; }
            if ! is_noreply "$(email_of "$ident")"; then
                echo "check-identity: $kind is not a GitHub noreply address. $hint" >&2
                exit 1
            fi
        done
        ;;
    --range)
        if [ -z "$range" ]; then echo "check-identity: --range needs <a>..<b>" >&2; exit 2; fi
        bad=0
        lines=$(git log --format='%h %ae %ce' "$range") || exit 2
        while read -r short author committer; do
            [ -n "$short" ] || continue
            if ! is_noreply "$author"; then
                echo "check-identity: $short has an author address that is not a GitHub noreply address" >&2
                bad=1
            fi
            # Commits created on github.com (merges, squashes) are committed by GitHub itself.
            if ! is_noreply "$committer" && [ "$committer" != "noreply@github.com" ]; then
                echo "check-identity: $short has a committer address that is not a GitHub noreply address" >&2
                bad=1
            fi
        done <<EOT
$lines
EOT
        exit "$bad"
        ;;
    *)
        echo "usage: check-identity.sh [--staged | --range <a>..<b>]" >&2
        exit 2
        ;;
esac
