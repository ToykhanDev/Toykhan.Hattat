#!/usr/bin/env bash
# Exercises the git hooks and policy scripts in a throwaway repository.
# Prints one "ok"/"FAIL" line per case and exits 1 if any case fails.
set -u

here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# Isolate from the caller's git configuration and environment.
export GIT_CONFIG_GLOBAL=/dev/null
export GIT_CONFIG_NOSYSTEM=1
unset HATTAT_FORBIDDEN_FILE HATTAT_FORBIDDEN_PATTERNS
unset GIT_DIR GIT_WORK_TREE GIT_INDEX_FILE
unset GIT_AUTHOR_NAME GIT_AUTHOR_EMAIL GIT_COMMITTER_NAME GIT_COMMITTER_EMAIL

good_email="12345+someone@users.noreply.github.com"
harmless="zz-no-such-word-zz"

failures=0
out=""
rc=0

run() {
    out=$("$@" 2>&1)
    rc=$?
}

check() {
    # check <description> <expected exit code> [text the output must contain]
    if [ "$rc" -ne "$2" ]; then
        echo "FAIL  $1 (exit $rc, expected $2)"
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    elif [ $# -ge 3 ] && ! printf '%s\n' "$out" | grep -qF -- "$3"; then
        echo "FAIL  $1 (output does not contain '$3')"
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    else
        echo "ok    $1"
    fi
}

reset_tree() {
    git reset -q --hard
    git clean -fdq
    git config user.email "$good_email"
}

pre_commit() { bash .githooks/pre-commit; }
commit_msg() { printf '%b' "$1" > "$work/msg"; bash .githooks/commit-msg "$work/msg"; }

repo="$work/repo"
mkdir -p "$repo/tools" "$repo/.githooks"
if ! cd "$repo"; then echo "FAIL  cannot enter the scratch repository"; exit 1; fi
git init -q -b main
git config user.name "Some One"
git config user.email "$good_email"
git config core.hooksPath .githooks
git config core.autocrlf false
cp "$root"/tools/*.sh tools/ 2>/dev/null
cp "$root"/.githooks/* .githooks/ 2>/dev/null
chmod +x .githooks/* tools/*.sh 2>/dev/null

# 1. Root commit on main is allowed while the repository is empty.
git add -A
HATTAT_FORBIDDEN_PATTERNS=$harmless run git commit -q -m "chore: root"
check "root commit on main in an empty repository passes" 0

# 2. Any later commit on main is rejected.
echo "one" > a.txt; git add a.txt
HATTAT_FORBIDDEN_PATTERNS=$harmless run pre_commit
check "commit on main after the root commit is rejected" 1
reset_tree

git switch -q -c work

# 3. Valid identity, clean file, valid message.
echo "# readme" > README.md; git add README.md
HATTAT_FORBIDDEN_PATTERNS=$harmless run git commit -q -m "docs: add readme"
check "valid identity, clean file and valid message commit" 0
reset_tree

# 4. Wrong identity.
git config user.email "someone@example.com"
echo "two" > b.txt; git add b.txt
HATTAT_FORBIDDEN_PATTERNS=$harmless run pre_commit
check "identity that is not a GitHub noreply address is rejected" 1
reset_tree

# 5. Forbidden pattern in file content, matched case-insensitively.
printf 'first\nsecond\nhas SecretWord here\n' > notes.txt; git add notes.txt
HATTAT_FORBIDDEN_PATTERNS=secretword run pre_commit
check "forbidden pattern in file content is rejected with file and line" 1 "notes.txt:3"
reset_tree

# 6. Forbidden pattern in a file name.
echo "x" > my-SecretWord-file.txt; git add my-SecretWord-file.txt
HATTAT_FORBIDDEN_PATTERNS=secretword run pre_commit
check "forbidden pattern in a file name is rejected" 1 "my-SecretWord-file.txt"
reset_tree

# 7. No pattern source at all must not pass silently.
echo "three" > c.txt; git add c.txt
run pre_commit
check "missing pattern source fails with exit 2" 2
reset_tree

# 8. Header that does not follow type(scope): subject.
run commit_msg "update stuff\n"
check "commit message without a type is rejected" 1

# 9. Forbidden trailer in the body.
run commit_msg "docs: add readme\n\nCo-Authored-By: x <y@z>\n"
check "commit message with a Co-Authored-By line is rejected" 1

# 10. Non-ASCII header.
run commit_msg "docs: add r\\0303\\0251sum\\0303\\0251\n"
check "commit message with a non-ASCII header is rejected" 1

# 11. Large new file outside the asset folders.
dd if=/dev/zero of=big.bin bs=1024 count=2048 2>/dev/null; git add big.bin
HATTAT_FORBIDDEN_PATTERNS=$harmless run pre_commit
check "newly added 2 MB file is rejected" 1 "big.bin"
reset_tree

# 12. A symbolic link whose target matches a pattern.
ln -s /srv/SecretWord/notes link-to-notes; git add link-to-notes
HATTAT_FORBIDDEN_PATTERNS=secretword run pre_commit
check "forbidden pattern in a symbolic link target is rejected" 1 "link-to-notes"
reset_tree

# 13. Merge commits keep git's header but may not carry attribution lines.
git rev-parse HEAD > "$(git rev-parse --git-dir)/MERGE_HEAD"
run commit_msg "Merge branch 'side'\n"
check "merge commit message with git's own header passes" 0
run commit_msg "Merge branch 'side'\n\nCo-Authored-By: x <y@z>\n"
check "merge commit message with a Co-Authored-By line is rejected" 1
rm -f "$(git rev-parse --git-dir)/MERGE_HEAD"

# 14. In CI the linter sees stored messages, where a line starting with # is content.
run bash tools/lint-commit.sh --stored <(printf '#junk\nfeat: fine\n')
check "stored commit message starting with # is rejected" 1

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
