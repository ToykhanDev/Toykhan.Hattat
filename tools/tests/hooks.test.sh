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

check_absent() {
    # check_absent <description> <text the output must not contain>
    if printf '%s\n' "$out" | grep -qF -- "$2"; then
        echo "FAIL  $1 (the output contains '$2')"
        printf '%s\n' "$out" | sed 's/^/      /'
        failures=$((failures + 1))
    else
        echo "ok    $1"
    fi
}

check_count() {
    # check_count <description> <text> <how many lines of the output must contain it>
    got=$(printf '%s\n' "$out" | grep -c -F -- "$2")
    if [ "$got" -ne "$3" ]; then
        echo "FAIL  $1 ($got line(s) of the output contain '$2', expected $3)"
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

# Commits what is staged with the hooks switched off, in this scratch repository only. The --range checks exist for
# commits that never went through the hooks (a pull request, a push from another machine), so the cases for them need
# such commits. Identity variables given before the call apply to this commit alone.
commit_unchecked() {
    git -c core.hooksPath=/dev/null commit -q -m "$1" || { echo "FAIL  cannot create the test commit '$1'"; exit 1; }
}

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

# 6. Forbidden pattern in a file name. The name is not printed (what the scripts print reaches the log of CI, which is public, and the list is
# private); the output says where the name is in the list of names that the scan read, so that the file can be found.
echo "x" > my-SecretWord-file.txt; git add my-SecretWord-file.txt
HATTAT_FORBIDDEN_PATTERNS=secretword run pre_commit
check "forbidden pattern in a file name is rejected, with the place of the name" 1 "forbidden pattern in file name: entry"
check_absent "and the name is not printed" "SecretWord"
check_absent "nor what matched of it, in any case" "secretword"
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

# 15. --range judges commits that were made without the hooks: forbidden content.
base=$(git rev-parse HEAD)
printf 'first\nhas SecretWord here\n' > leaked.txt; git add leaked.txt
commit_unchecked "docs: add notes"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range rejects a commit whose content has a forbidden pattern" 1 "leaked.txt:2"
git reset -q --hard "$base"

# 16. --range: the author must have a GitHub noreply address, even where the committer is GitHub itself.
base=$(git rev-parse HEAD)
echo "a" > a-author.txt; git add a-author.txt
GIT_AUTHOR_EMAIL=someone@example.com commit_unchecked "chore: wrong author"
run bash tools/check-identity.sh --range "$base..HEAD"
check "--range rejects a commit whose author is not a noreply address" 1 "author address"
git reset -q --hard "$base"

echo "b" > b-author.txt; git add b-author.txt
GIT_AUTHOR_EMAIL=noreply@github.com commit_unchecked "chore: github as author"
run bash tools/check-identity.sh --range "$base..HEAD"
check "--range rejects noreply@github.com as an author" 1 "author address"
git reset -q --hard "$base"

# 17. --range: commits made on github.com (merges, squashes) are committed by GitHub itself.
echo "c" > c-committer.txt; git add c-committer.txt
GIT_COMMITTER_NAME=GitHub GIT_COMMITTER_EMAIL=noreply@github.com commit_unchecked "chore: committed by github"
run bash tools/check-identity.sh --range "$base..HEAD"
check "--range accepts noreply@github.com as the committer" 0
git reset -q --hard "$base"

# 18. A large file may be added in a test asset folder, but moving or copying it out of there is adding it elsewhere.
mkdir -p tests/x/assets
dd if=/dev/zero of=tests/x/assets/big.bin bs=1024 count=2048 2>/dev/null; git add tests/x/assets/big.bin
HATTAT_FORBIDDEN_PATTERNS=$harmless run git commit -q -m "test: add a large asset"
check "newly added 2 MB file in a test asset folder is allowed" 0
git mv tests/x/assets/big.bin big.bin
HATTAT_FORBIDDEN_PATTERNS=$harmless run pre_commit
check "2 MB file moved out of a test asset folder is rejected" 1 "big.bin"
reset_tree

# A copy is a new file too. With diff.renames=copies, which is a setting some developers have, git lists a copy as
# status C instead of A, so the hook must not depend on that setting. Git takes a file as the source of a copy only
# when the same change modifies it, hence the byte appended to the original.
git config diff.renames copies
cp tests/x/assets/big.bin copy.bin
printf 'x' >> tests/x/assets/big.bin
git add copy.bin tests/x/assets/big.bin
run git diff --cached --name-status
check "with diff.renames=copies git lists the copied file as a copy, which the next case relies on" 0 "C100"
HATTAT_FORBIDDEN_PATTERNS=$harmless run pre_commit
check "2 MB file copied out of a test asset folder is rejected where git detects copies" 1 "copy.bin"
git config --unset diff.renames
reset_tree

# 19. File names are matched as they are, not as git prints them by default: "caf\303\251" for a name with an accent.
accent=$(printf 'caf\303\251')
echo "x" > "$accent-secret.txt"; git add "$accent-secret.txt"
HATTAT_FORBIDDEN_PATTERNS=$accent run pre_commit
check "forbidden non-ASCII pattern in a non-ASCII file name is rejected" 1 "forbidden pattern in file name: entry"
check_absent "and the name is not printed" "secret.txt"
HATTAT_FORBIDDEN_PATTERNS=$accent run bash tools/check-forbidden.sh --all
check "--all rejects a forbidden non-ASCII pattern in a non-ASCII file name" 1 "forbidden pattern in file name: entry"
check_absent "and --all does not print the name" "secret.txt"
base=$(git rev-parse HEAD)
commit_unchecked "docs: add a file"
HATTAT_FORBIDDEN_PATTERNS=$accent run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range rejects a forbidden non-ASCII pattern in a non-ASCII file name" 1 "forbidden pattern in file name: entry"
check_absent "and --range does not print the name" "secret.txt"
git reset -q --hard "$base"

# 20. The target of a symbolic link is checked also when the link has a non-ASCII name.
ln -s /srv/SecretWord/notes "$accent-link"
HATTAT_FORBIDDEN_PATTERNS=secretword run bash tools/check-forbidden.sh --all
check "--all rejects a forbidden pattern in the target of a link with a non-ASCII name" 1 "$accent-link"
reset_tree

# 21. A pattern list that grep cannot read must fail the scan, not pass it. The first case is rejected by git grep as
# well. The second is the one that matters here: git grep, which scans the contents, accepts it, but the scans of
# names, link targets and messages run grep itself. Whether a pattern is accepted by one and rejected by the other
# depends on the regex library and on the locale ('[a-\d]' is such a pattern with glibc in en_US.UTF-8, but not in
# C.UTF-8), so that case runs only where the pattern behaves that way.
echo "y" > d.txt; git add d.txt
HATTAT_FORBIDDEN_PATTERNS=$'fine\n(' run pre_commit
check "an invalid regular expression in the pattern list fails with exit 2" 2
reset_tree

divergent='[a-\d]'
printf '%s\n' "$divergent" > "$work/divergent.txt"
# The options are those check-forbidden.sh uses; with -i left out, git grep rejects this pattern too.
git grep -q -i -E -f "$work/divergent.txt" > /dev/null 2>&1; git_grep_status=$?
grep -i -E -f "$work/divergent.txt" < /dev/null > /dev/null 2>&1; grep_status=$?
if [ "$git_grep_status" -le 1 ] && [ "$grep_status" -eq 2 ]; then
    echo "z" > e.txt; git add e.txt
    HATTAT_FORBIDDEN_PATTERNS=$divergent run pre_commit
    check "a pattern that grep rejects but git grep accepts fails with exit 2" 2 "grep failed with exit status 2"
    reset_tree
else
    echo "skip  a pattern that grep rejects but git grep accepts (the two agree on '$divergent' in this locale)"
fi

# 21c. What a scan that cannot be carried out prints must not repeat the pattern list. The list is private (it is kept
# outside the repository) and the output of a failed scan reaches the log of CI, which is public. "zz-secret-zz" stands
# for a private word; no message of the scripts contains it. The tools that fail may print the pattern that they could not
# use: git grep does ("In '<file>' at 1, '<pattern>': Invalid regular expression"), and so does the grep of busybox, which
# is the grep of Alpine. Each mode runs its scans in its own way, so each is tried.
secret="zz-secret-zz"
invalid="fine"$'\n'"$secret["
echo "y" > g.txt; git add g.txt
HATTAT_FORBIDDEN_PATTERNS=$invalid run bash tools/check-forbidden.sh --staged
check "a pattern list that git grep cannot read fails the scan of the index with exit 2" 2
check_absent "the failed scan of the index does not print the pattern" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$invalid run pre_commit
check "a pattern list that git grep cannot read fails the pre-commit hook with exit 2" 2
check_absent "the failed pre-commit hook does not print the pattern" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$invalid run bash tools/check-forbidden.sh --all
check "a pattern list that git grep cannot read fails the scan of the tree with exit 2" 2
check_absent "the failed scan of the tree does not print the pattern" "$secret"
reset_tree

base=$(git rev-parse HEAD)
echo "y" > g.txt; git add g.txt
commit_unchecked "chore: add a file"
HATTAT_FORBIDDEN_PATTERNS=$invalid run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a pattern list that git grep cannot read fails the scan of a range with exit 2" 2
check_absent "the failed scan of a range does not print the pattern" "$secret"
git reset -q --hard "$base"

if [ "$git_grep_status" -le 1 ] && [ "$grep_status" -eq 2 ]; then
    # The pattern that git grep accepts and grep rejects, with the private word in front of it.
    echo "z" > h.txt; git add h.txt
    HATTAT_FORBIDDEN_PATTERNS="$secret$divergent" run bash tools/check-forbidden.sh --staged
    check "a pattern list that only grep cannot read fails the scan with exit 2" 2 "grep failed with exit status 2"
    check_absent "the failed scan of names does not print the pattern" "$secret"
    reset_tree
fi

# A grep that prints the pattern list that it was given when it fails, as busybox grep does. It fails when its input
# contains GREP_FAILS_HERE, so that each case fails exactly one of the places that run grep.
leaky_bin="$work/leaky-bin"
mkdir -p "$leaky_bin"
{
    printf '#!/usr/bin/env bash\nreal_grep=%q\n' "$(command -v grep)"
    cat <<'EOF'
pattern_file=""; previous=""
for argument in "$@"; do
    if [ "$previous" = "-f" ]; then pattern_file=$argument; fi
    previous=$argument
done
input=$(cat; echo x); input=${input%x}
case "$input" in
    *GREP_FAILS_HERE*)
        if [ -n "$pattern_file" ]; then echo "grep: bad regex '$(cat "$pattern_file")': Unmatched [" >&2; fi
        exit 2 ;;
esac
printf '%s' "$input" | "$real_grep" "$@"
EOF
} > "$leaky_bin/grep"
chmod +x "$leaky_bin/grep"

echo "x" > GREP_FAILS_HERE.txt; git add GREP_FAILS_HERE.txt
PATH="$leaky_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --staged
check "a grep that fails over the file names fails with exit 2, whatever it prints" 2 "grep failed with exit status 2"
check_absent "the failed grep over the file names does not put the pattern into the output" "$secret"
reset_tree

ln -s GREP_FAILS_HERE some-link; git add some-link
PATH="$leaky_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --staged
check "a grep that fails over a link target in the index fails with exit 2, whatever it prints" 2 "grep failed with exit status 2"
check_absent "the failed grep over a link target in the index does not put the pattern into the output" "$secret"
reset_tree

ln -s GREP_FAILS_HERE some-link
PATH="$leaky_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --all
check "a grep that fails over a link target in the tree fails with exit 2, whatever it prints" 2 "grep failed with exit status 2"
check_absent "the failed grep over a link target in the tree does not put the pattern into the output" "$secret"
reset_tree

base=$(git rev-parse HEAD)
echo "w" > i.txt; git add i.txt
commit_unchecked "chore: GREP_FAILS_HERE"
PATH="$leaky_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a grep that fails over a commit message fails with exit 2, whatever it prints" 2 "grep failed with exit status 2"
check_absent "the failed grep over a commit message does not put the pattern into the output" "$secret"
git reset -q --hard "$base"

# 22. The same rule for each place that runs grep, whatever the pattern list: a grep that fails (status above 1)
# must not be read as "no match". The grep used here is a stand-in that fails when its input contains
# GREP_FAILS_HERE, so that each case fails exactly one of the four places.
fake_bin="$work/fake-bin"
mkdir -p "$fake_bin"
{
    printf '#!/usr/bin/env bash\nreal_grep=%q\n' "$(command -v grep)"
    cat <<'EOF'
input=$(cat; echo x); input=${input%x}
case "$input" in
    *GREP_FAILS_HERE*) exit 2 ;;
esac
printf '%s' "$input" | "$real_grep" "$@"
EOF
} > "$fake_bin/grep"
chmod +x "$fake_bin/grep"

echo "x" > GREP_FAILS_HERE.txt; git add GREP_FAILS_HERE.txt
PATH="$fake_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$harmless run bash tools/check-forbidden.sh --staged
check "a failing grep over the file names fails with exit 2" 2 "grep failed with exit status 2"
reset_tree

ln -s GREP_FAILS_HERE some-link; git add some-link
PATH="$fake_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$harmless run bash tools/check-forbidden.sh --staged
check "a failing grep over a link target in the index fails with exit 2" 2 "grep failed with exit status 2"
reset_tree

ln -s GREP_FAILS_HERE some-link
PATH="$fake_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$harmless run bash tools/check-forbidden.sh --all
check "a failing grep over a link target in the working tree fails with exit 2" 2 "grep failed with exit status 2"
reset_tree

base=$(git rev-parse HEAD)
echo "w" > f.txt; git add f.txt
commit_unchecked "chore: GREP_FAILS_HERE"
PATH="$fake_bin:$PATH" HATTAT_FORBIDDEN_PATTERNS=$harmless run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a failing grep over a commit message fails with exit 2" 2 "grep failed with exit status 2"
git reset -q --hard "$base"

# 23. .gitignore: only the folder out/ at the root is ignored (the sample program writes there), not every folder that is called out.
mkdir -p "$work/ignores/out" "$work/ignores/samples/Sample/out" "$work/ignores/src/Lib/bin" "$work/ignores/artifacts/packages"
git -C "$work/ignores" init -q
cp "$root/.gitignore" "$work/ignores/.gitignore"
run git -C "$work/ignores" check-ignore -q out/hello.pdf
check "the folder out/ at the root is ignored" 0
run git -C "$work/ignores" check-ignore -q samples/Sample/out/data.txt
check "a folder called out below the root is not ignored" 1
run git -C "$work/ignores" check-ignore -q src/Lib/bin/Release/Lib.dll
check "a folder bin at any depth is still ignored" 0
run git -C "$work/ignores" check-ignore -q artifacts/packages/Toykhan.Hattat.0.1.0.nupkg
check "the folder artifacts is still ignored" 0

# 24. A name that has the private word is never printed, whichever scan finds it (the scans print where a name is, not what it is, because
# the log of CI is public and the list is private; "zz-secret-zz" stands for a private word, as in 21c). The same for the path of a file
# that is named because its content has the word, or because it is a link whose target has it: the path may have the word too.
reset_tree
echo "x" > "$secret-file.txt"; git add "$secret-file.txt"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --staged
check "a name that has the private word is rejected in the index" 1 "forbidden pattern in file name: entry"
check_absent "and the scan of the index does not print it" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$secret run pre_commit
check "a name that has the private word is rejected by the hook" 1 "forbidden pattern in file name: entry"
check_absent "and the hook does not print it" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --all
check "a name that has the private word is rejected in the tree" 1 "forbidden pattern in file name: entry"
check_absent "and the scan of the tree does not print it" "$secret"
reset_tree

base=$(git rev-parse HEAD)
echo "x" > "$secret-file.txt"; git add "$secret-file.txt"
commit_unchecked "docs: add a file"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a name that has the private word is rejected in a range" 1 "forbidden pattern in file name: entry"
check_absent "and the scan of a range does not print it" "$secret"
git reset -q --hard "$base"

printf 'first\nhas zz-secret-zz here\n' > "$secret.txt"; git add "$secret.txt"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --staged
check "a file whose content has the private word is rejected" 1 "forbidden pattern in content:"
check_absent "and the path of a file that has the word in its name too is not printed with the line" "$secret"
reset_tree

base=$(git rev-parse HEAD)
printf 'first\nhas zz-secret-zz here\n' > "$secret.txt"; git add "$secret.txt"
commit_unchecked "docs: add notes"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a range with a file whose content has the private word is rejected" 1 "forbidden pattern in content:"
check_absent "and the path with the word in it is not printed" "$secret"
git reset -q --hard "$base"

ln -s "/srv/$secret/notes" "$secret-link"; git add "$secret-link"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --staged
check "a link whose target has the private word is rejected" 1 "forbidden pattern in symbolic link target:"
check_absent "and the name of the link, which has it too, is not printed" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$secret run bash tools/check-forbidden.sh --all
check "a link whose target has the private word is rejected in the tree" 1 "forbidden pattern in symbolic link target:"
check_absent "and the scan of the tree does not print the name of the link either" "$secret"
reset_tree

# 25. A scan that git grep could not carry out says why: a list with an expression that git grep cannot use, or git itself (here there is no
# repository for it to read). The message names the tool and its exit status, and neither part of it is the pattern list.
mkdir -p "$work/not-a-repository"
out=$(cd "$work/not-a-repository" && HATTAT_FORBIDDEN_PATTERNS=$harmless bash "$repo/tools/check-forbidden.sh" --staged 2>&1); rc=$?
check "a git that fails makes the scan fail with exit 2" 2 "the scan could not run: git grep failed with exit status"
check "and the message says that git failed, not the list of patterns" 2 "The failure is git's"
check_absent "and it does not say that a pattern is at fault" "git grep cannot use"
HATTAT_FORBIDDEN_PATTERNS=$invalid run bash tools/check-forbidden.sh --staged
check "a pattern list that git grep cannot read says that the scan could not run" 2 "the scan could not run"
check "and that an expression of the list is what git grep cannot use" 2 "An expression of the pattern list is one that git grep cannot use"
check_absent "and it does not say that git failed" "The failure is git's"
check_absent "and it does not print the pattern list either" "$secret"

# 26. Tree lines: "tree [!path ...] => expression". The expression is looked for in the files as they are now (--staged and --all): in the
# contents of the text files, in the names and in the targets of the links. It is not looked for in the history (--range). Each !path leaves a
# file, or a folder and all that is in it, out of that line. "zz-tree-zz" stands for a private word, as "zz-secret-zz" does above.
word="zz-tree-zz"
tree_list="tree => $word"
reset_tree

printf 'first\nhas ZZ-Tree-ZZ here\n' > notes.txt; git add notes.txt
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a tree line finds its word in a staged file, in any case, and says where" 1 "forbidden pattern in content: notes.txt:2"
check_absent "and the word is not printed" "$word"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run pre_commit
check "the pre-commit hook rejects the staged file" 1 "notes.txt:2"
reset_tree

printf 'first\nhas zz-tree-zz here\n' > notes.txt
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "--staged does not look at a file that is not in the index" 0
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all finds the word in a file that is not tracked" 1 "forbidden pattern in content: notes.txt:2"
reset_tree

echo "x" > "my-$word-file.txt"; git add "my-$word-file.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a tree line finds its word in a file name, and tells the place of the name" 1 "forbidden pattern in file name: entry"
check_absent "and the name is not printed" "$word"
reset_tree
echo "x" > "my-$word-file.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all finds its word in the name of a file that is not tracked" 1 "forbidden pattern in file name: entry"
check_absent "and --all does not print the name" "$word"
reset_tree

ln -s "/srv/$word/notes" link-to-notes; git add link-to-notes
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a tree line finds its word in the target of a staged link" 1 "forbidden pattern in symbolic link target: link-to-notes"
check_absent "and the target is not printed" "$word"
reset_tree
ln -s "/srv/$word/notes" link-to-notes
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all finds its word in the target of a link that is not tracked" 1 "forbidden pattern in symbolic link target: link-to-notes"
reset_tree

echo "clean" > clean.txt; git add clean.txt
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a list of tree lines alone lets a clean index pass" 0
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "and a clean tree" 0
reset_tree

# The history is not looked at for a tree line. A plain line next to it is, as it was.
base=$(git rev-parse HEAD)
printf 'first\nhas zz-tree-zz here\nhas zz-plain-zz here\n' > leaked.txt
echo "x" > "$word-name.txt"
ln -s "/srv/$word/notes" leaked-link
git add leaked.txt "$word-name.txt" leaked-link
commit_unchecked "docs: add notes"
HATTAT_FORBIDDEN_PATTERNS=$tree_list$'\n'"$harmless" run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range does not look for a tree line in the content, the names and the links of a commit" 0
HATTAT_FORBIDDEN_PATTERNS=$tree_list$'\n'"zz-plain-zz" run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range looks for a line of the list that is not a tree line" 1 "leaked.txt:3"
check_absent "and not for the tree line next to it" "leaked.txt:2"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --range "$base..HEAD"
check "a list of tree lines alone gives --range nothing to look for, which is an error and not a clean result" 2 "--range has nothing to look for"
check_absent "and the message has not the word" "$word"
HATTAT_FORBIDDEN_PATTERNS=$tree_list$'\n'"zz-plain-zz" run bash tools/check-forbidden.sh --all
check "--all looks for the tree line and the plain line together: the content" 1 "leaked.txt:2"
check "and the plain line" 1 "leaked.txt:3"
check "and the name" 1 "forbidden pattern in file name: entry"
check "and the link" 1 "forbidden pattern in symbolic link target: leaked-link"
HATTAT_FORBIDDEN_PATTERNS=$tree_list$'\n'"zz-plain-zz" run bash tools/check-forbidden.sh --staged
check "--staged looks for both as well" 1 "leaked.txt:3"
check "and a tree line in the same run" 1 "leaked.txt:2"
git reset -q --hard "$base"

# !path: a file, or a folder with all that is in it, is left out of that line; the line goes on looking elsewhere.
mkdir -p docs/allowed/sub docs/allowed-not other
printf 'has zz-tree-zz\n' > docs/allowed/a.txt
printf 'has zz-tree-zz\n' > docs/allowed/sub/b.txt
printf 'has zz-tree-zz\n' > docs/allowed-not/c.txt
printf 'has zz-tree-zz\n' > other/d.txt
git add docs other
HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed => $word" run bash tools/check-forbidden.sh --staged
check "a folder that a tree line leaves out is left out with what is below it, and another folder with the same beginning is not" 1 "docs/allowed-not/c.txt:1"
check "and the line goes on looking in another folder" 1 "other/d.txt:1"
check_absent "and the folder that is left out is not looked at" "docs/allowed/"
HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed !./docs/allowed-not/ !/other => $word" run bash tools/check-forbidden.sh --staged
check "a path may begin with ./ or / and end with /, and a line may leave out many paths" 0
HATTAT_FORBIDDEN_PATTERNS="tree  !docs/allowed	!docs/allowed-not !other => $word" run bash tools/check-forbidden.sh --all
check "the words are told apart by any run of spaces and tabs" 0
HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed/a.txt => $word" run bash tools/check-forbidden.sh --all
check "a file that a tree line leaves out is left out, and the files near it are not" 1 "docs/allowed/sub/b.txt:1"
check_absent "and the file is not looked at" "docs/allowed/a.txt"
HATTAT_FORBIDDEN_PATTERNS=$'tree !docs => zz-one-zz\ntree => zz-two-zz' run bash tools/check-forbidden.sh --staged
check "a line that leaves out a path does not leave it out of the next line" 0
printf 'zz-one-zz\nzz-two-zz\n' > docs/two.txt; git add docs/two.txt
HATTAT_FORBIDDEN_PATTERNS=$'tree !docs => zz-one-zz\ntree => zz-two-zz' run bash tools/check-forbidden.sh --staged
check "so that the next line finds its word in the folder that the first leaves out" 1 "docs/two.txt:2"
check_absent "and the first does not" "docs/two.txt:1"
HATTAT_FORBIDDEN_PATTERNS=$'tree => zz-one-zz\ntree => zz-two-zz' run bash tools/check-forbidden.sh --staged
check "two lines that leave out the same paths look for their words together: the first" 1 "docs/two.txt:1"
check "and the second" 1 "docs/two.txt:2"
reset_tree

mkdir -p docs/allowed other
echo x > "docs/allowed/$word-name.txt"; echo x > "other/$word-name.txt"
ln -s "/srv/$word" docs/allowed/lnk; ln -s "/srv/$word" other/lnk
git add docs other
HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed => $word" run bash tools/check-forbidden.sh --staged
check_count "a folder that a tree line leaves out is left out of the names too: one name is found" "forbidden pattern in file name" 1
check_count "and of the targets of links: one link is found" "forbidden pattern in symbolic link target" 1
check "and it is the link that is not in the folder" 1 "symbolic link target: other/lnk"
HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed => $word" run bash tools/check-forbidden.sh --all
check_count "the same where the files are not in the index: one name" "forbidden pattern in file name" 1
check_count "and one link" "forbidden pattern in symbolic link target" 1
reset_tree

# A path is a path and not a glob: a star is a star.
printf 'has zz-tree-zz\n' > 'we*ird.txt'; printf 'has zz-tree-zz\n' > weird.txt; git add 'we*ird.txt' weird.txt
HATTAT_FORBIDDEN_PATTERNS='tree !we*ird.txt => zz-tree-zz' run bash tools/check-forbidden.sh --staged
check "a path that has a star in it is left out as it is, and does not stand for other files" 1 "weird.txt:1"
check_absent "and the file with the star is left out" "we*ird.txt"
reset_tree

# The path is from the root of the repository, whatever folder the script runs in.
mkdir -p docs/allowed; printf 'has zz-tree-zz\n' > docs/allowed/a.txt; printf 'has zz-tree-zz\n' > docs/b.txt; git add docs
out=$(cd docs && HATTAT_FORBIDDEN_PATTERNS="tree !docs/allowed => $word" bash "$repo/tools/check-forbidden.sh" --staged 2>&1); rc=$?
check "a path of a tree line is from the root of the repository, whatever folder the script runs in" 1 "b.txt:1"
check_absent "and the folder that is left out is left out" "allowed"
reset_tree

# A binary file is not read for a tree line, but its name is. A line that is not a tree line reads it as it did.
printf 'bin\000 has zz-tree-zz\n' > data.bin; git add data.bin
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a tree line does not read a binary file" 0
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "and --all does not either" 0
HATTAT_FORBIDDEN_PATTERNS=$word run bash tools/check-forbidden.sh --staged
check "(a line that is not a tree line reads it)" 1 "data.bin"
reset_tree
printf 'bin\000 has a word\n' > "$word-data.bin"; git add "$word-data.bin"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "the name of a binary file is looked at" 1 "forbidden pattern in file name: entry"
reset_tree

# Names with a space and with characters that are not ASCII. The place of a match is printed as the name is, and not as git quotes it
# ("caf\303\251"), so that a name that has a pattern that is not ASCII is known as one and is not printed.
printf 'has zz-tree-zz\n' > "my notes.txt"; git add "my notes.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a file name with a space is printed whole" 1 "forbidden pattern in content: my notes.txt:1"
reset_tree
printf 'has zz-tree-zz\n' > "$accent-notes.txt"; git add "$accent-notes.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a file name with a character that is not ASCII is printed as it is" 1 "forbidden pattern in content: $accent-notes.txt:1"
check_absent "and not as git quotes it" '\303'
reset_tree
printf 'has %s here\n' "$accent" > "$accent-x.txt"; git add "$accent-x.txt"
HATTAT_FORBIDDEN_PATTERNS="tree => $accent" run bash tools/check-forbidden.sh --staged
check "a name that has a pattern that is not ASCII is not printed with the line that matched" 1 "forbidden pattern in content: (a name with a forbidden pattern; it is not printed):1"
check_absent "so that the word is not in the output" "caf"
check_absent "nor as git quotes it" '\303'
reset_tree
mkdir -p "$accent-dir" other; printf 'has zz-tree-zz\n' > "$accent-dir/a.txt"; printf 'has zz-tree-zz\n' > other/d.txt; echo x > "$accent-dir/$word.txt"
ln -s "/srv/$word" "$accent-dir/lnk"
git add "$accent-dir" other
HATTAT_FORBIDDEN_PATTERNS="tree !$accent-dir => $word" run bash tools/check-forbidden.sh --staged
check "a path that is not ASCII is left out" 1 "other/d.txt:1"
check_count "in the contents" "forbidden pattern in content" 1
check_count "in the names" "forbidden pattern in file name" 0
check_count "and in the links" "forbidden pattern in symbolic link target" 0
reset_tree

# The name of a link or of a file that has the word is not printed with a match either.
ln -s "/srv/$word/notes" "$word-link"; git add "$word-link"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a link whose target and name have the word is found" 1 "forbidden pattern in symbolic link target:"
check_absent "and its name is not printed" "$word"
reset_tree

# A list that is a file, with the line ends of Windows.
printf 'tree !docs => %s\r\nzz-plain-zz\r\n' "$word" > "$work/crlf-list.txt"
mkdir -p docs other; printf 'has zz-tree-zz\n' > docs/a.txt; printf 'has zz-tree-zz\n' > other/b.txt; printf 'has zz-plain-zz\n' > docs/c.txt
git add docs other
HATTAT_FORBIDDEN_FILE="$work/crlf-list.txt" run bash tools/check-forbidden.sh --staged
check "a list with CRLF line ends works: the tree line finds a word outside the folder that it leaves out" 1 "other/b.txt:1"
check_absent "and leaves the folder out" "docs/a.txt"
check "and the plain line is not spoilt by the carriage return" 1 "docs/c.txt:1"
reset_tree

# A tree line that is wrong is never skipped. The message gives the number of the line and nothing of what is in it.
echo "fine" > clean.txt; git add clean.txt
for bad in \
    "tree !docs $secret" \
    "tree =>" \
    "tree => " \
    "tree =>     " \
    "tree docs => $secret" \
    "tree ! => $secret" \
    "tree !/ => $secret" \
    "tree !./ => $secret" \
    "tree !. => $secret" \
    "tree !a/../b => $secret" \
    "tree => ${secret}[" \
    "tree => ($secret" \
    "  TREE => ${secret}[" \
    "tree"; do
    HATTAT_FORBIDDEN_PATTERNS=$'zz-fine-zz\n'"$bad" run bash tools/check-forbidden.sh --staged
    check "a tree line that is wrong stops the scan of the index with exit 2: '${bad//$secret/W}'" 2 "line 2 of the pattern list is a tree line that cannot be used"
    check_absent "and the message has not the word" "$secret"
done
HATTAT_FORBIDDEN_PATTERNS="tree => ${secret}[" run bash tools/check-forbidden.sh --staged
check "the number of the line is that of the list, whichever line it is: the first" 2 "line 1 of the pattern list"
HATTAT_FORBIDDEN_PATTERNS=$'zz-fine-zz\n\n  \ntree => '"${secret}[" run bash tools/check-forbidden.sh --staged
check "and blank lines are counted" 2 "line 4 of the pattern list"
HATTAT_FORBIDDEN_PATTERNS=$'zz-fine-zz\ntree => '"${secret}[" run bash tools/check-forbidden.sh --all
check "a tree line that is wrong stops the scan of the tree" 2 "line 2 of the pattern list"
check_absent "without the word" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$'zz-fine-zz\ntree => '"${secret}[" run bash tools/check-forbidden.sh --range "$base..HEAD"
check "and the scan of a range, which does not look for tree lines" 2 "line 2 of the pattern list"
check_absent "without the word" "$secret"
HATTAT_FORBIDDEN_PATTERNS=$'zz-fine-zz\ntree => '"${secret}[" run pre_commit
check "and the pre-commit hook" 2 "line 2 of the pattern list"
HATTAT_FORBIDDEN_PATTERNS=$'tree => \ntree => zz-fine-zz' run bash tools/check-forbidden.sh --staged
check "an empty expression, which would match every line, is an error and not a list that finds everything or nothing" 2 "its expression is empty"
reset_tree

# A list or a file that is not as it should be does not let a word through, and where the script is called from does not matter.
# A list with a byte order mark (a file that a program of Windows saved): the first line is a tree line, or a plain line, as any other.
printf 'has %s here\n' "$word" > notes.txt; printf 'has zz-plain-zz here\n' > plain.txt; git add notes.txt plain.txt
printf '\357\273\277tree => %s\n' "$word" > "$work/bom-list.txt"
HATTAT_FORBIDDEN_FILE="$work/bom-list.txt" run bash tools/check-forbidden.sh --staged
check "a list that begins with a byte order mark has its first line, a tree line, read as one" 1 "notes.txt:1"
printf '\357\273\277zz-plain-zz\n' > "$work/bom-list.txt"
HATTAT_FORBIDDEN_FILE="$work/bom-list.txt" run bash tools/check-forbidden.sh --staged
check "and a plain line the same" 1 "plain.txt:1"
reset_tree

# A tree line with a byte that is not valid UTF-8 is not left out by grep as a line of a binary file: the word before the byte is looked for.
printf 'has %s here\n' "$word" > notes.txt; git add notes.txt
printf 'tree => zz-fine-zz\ntree => %s|zz-\351-zz\n' "$word" > "$work/latin1-list.txt"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_FILE="$work/latin1-list.txt" run bash tools/check-forbidden.sh --staged
check "a tree line that has a byte that is not valid UTF-8 is not skipped" 1 "notes.txt:1"
printf 'has zz-plain-zz here\n' > plain.txt; git add plain.txt
printf 'zz-fine-zz\nzz-plain-zz|zz-\351-zz\n' > "$work/latin1-list.txt"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_FILE="$work/latin1-list.txt" run bash tools/check-forbidden.sh --staged
check "and a line that is not a tree line is not either" 1 "plain.txt:1"
reset_tree

# The place of a match is told by its path and its line number, and the colon of a name is not taken for the end of the path.
printf 'has %s here\n' "$word" > "a:b.txt"; printf 'has %s here\n' "$word" > "x:$word-name.txt"; git add "a:b.txt" "x:$word-name.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a name with a colon is printed whole, with the line" 1 "forbidden pattern in content: a:b.txt:1"
check "and one that has the word is not printed, and the line is still told" 1 "forbidden pattern in content: (a name with a forbidden pattern; it is not printed):1"
check_absent "so that the word is not in the output" "$word"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all does as --staged" 1 "forbidden pattern in content: (a name with a forbidden pattern; it is not printed):1"
check_absent "and does not print the word either" "$word"
HATTAT_FORBIDDEN_PATTERNS=$word run bash tools/check-forbidden.sh --staged
check "a line that is not a tree line prints the place of a name with a colon in the same way" 1 "forbidden pattern in content: (a name with a forbidden pattern; it is not printed):1"
check_absent "and does not print the word" "$word"
base=$(git rev-parse HEAD)
commit_unchecked "docs: add colons"
HATTAT_FORBIDDEN_PATTERNS=$word run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range tells the place in a commit, of a name with a colon, as well" 1 "(a name with a forbidden pattern; it is not printed):1"
check_absent "and --range does not print the word" "$word"
git reset -q --hard "$base"

# A tracked file that .gitignore matches too (git add -f) is read by --all, which is what CI runs for a tree line.
printf 'ignored.txt\n' > .gitignore
printf 'has %s here\n' "$word" > ignored.txt; printf 'has %s here\n' "$word" > shown.txt; printf 'has zz-plain-zz here\n' > plain-ignored.txt
printf 'plain-ignored.txt\n' >> .gitignore
git add -f ignored.txt plain-ignored.txt; git add shown.txt
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all reads a tracked file that is ignored too, for a tree line" 1 "forbidden pattern in content: ignored.txt:1"
check "and the others as it did" 1 "forbidden pattern in content: shown.txt:1"
check_count "and each file is found once" "forbidden pattern in content" 2
HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh --all
check "and for a line that is not a tree line" 1 "forbidden pattern in content: plain-ignored.txt:1"
check_count "once" "forbidden pattern in content" 1
HATTAT_FORBIDDEN_PATTERNS="tree !ignored.txt => $word" run bash tools/check-forbidden.sh --all
check "a tracked file that is ignored is left out by !path as any other" 1 "forbidden pattern in content: shown.txt:1"
check_count "and only that is found" "forbidden pattern in content" 1
reset_tree

# A file name that has a byte that is not valid UTF-8 is looked at: grep prints nothing for a line that it takes for binary.
latin1_tree=$(printf 'my-%s-\351.txt' "$word"); latin1_plain=$(printf 'my-zz-plain-zz-\351.txt')
echo x > "$latin1_tree"; git add "$latin1_tree"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a name with a byte that is not valid UTF-8 is looked at for a tree line: --staged" 1 "forbidden pattern in file name: entry"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "and --all" 1 "forbidden pattern in file name: entry"
reset_tree
echo x > "$latin1_plain"; git add "$latin1_plain"
LC_ALL=C.UTF-8 HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh --staged
check "and for a line that is not a tree line" 1 "forbidden pattern in file name: entry"
reset_tree

# Names and targets in the case that the line does not have, and a name that is not ASCII, with --all and --staged.
echo x > "my-ZZ-TREE-ZZ-file.txt"; git add "my-ZZ-TREE-ZZ-file.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "a tree line does not tell the case of letters in a name: --staged" 1 "forbidden pattern in file name: entry"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "and --all" 1 "forbidden pattern in file name: entry"
reset_tree
ln -s "/srv/ZZ-TREE-ZZ/notes" link-to-notes; git add link-to-notes
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --staged
check "nor in the target of a link: --staged" 1 "forbidden pattern in symbolic link target: link-to-notes"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "and --all" 1 "forbidden pattern in symbolic link target: link-to-notes"
reset_tree
echo x > "$accent-x.txt"; git add "$accent-x.txt"
HATTAT_FORBIDDEN_PATTERNS="tree => $accent" run bash tools/check-forbidden.sh --staged
check "a tree line finds a pattern that is not ASCII in a name that is not ASCII: --staged" 1 "forbidden pattern in file name: entry"
HATTAT_FORBIDDEN_PATTERNS="tree => $accent" run bash tools/check-forbidden.sh --all
check "and --all, which lists the names as they are and not as git quotes them" 1 "forbidden pattern in file name: entry"
reset_tree

# Called from a folder below the root, the script reads the whole of the repository. Each kind of find is in the root, and the call is from sub/.
mkdir -p sub
printf 'has %s here\n' "$word" > notes.txt; printf 'has zz-plain-zz here\n' > plain.txt; echo x > "my-$word-file.txt"; ln -s "/srv/$word/notes" link-to-notes
git add notes.txt plain.txt "my-$word-file.txt" link-to-notes
printf '%s\n' "tree => $word" "zz-plain-zz" > "$work/sub-list.txt"
for call in --staged --all; do
    out=$(cd sub && HATTAT_FORBIDDEN_FILE="$work/sub-list.txt" bash "$repo/tools/check-forbidden.sh" "$call" 2>&1); rc=$?
    check "$call from a folder below the root: the content of a file in the root, for a tree line" 1 "forbidden pattern in content: notes.txt:1"
    check "and for a line that is not a tree line" 1 "forbidden pattern in content: plain.txt:1"
    check "and a name" 1 "forbidden pattern in file name: entry"
    check "and the target of a link" 1 "forbidden pattern in symbolic link target: link-to-notes"
done
out=$(cd sub && HATTAT_FORBIDDEN_FILE="../../sub-list.txt" bash "$repo/tools/check-forbidden.sh" --staged 2>&1); rc=$?
check "a path to the list that is not absolute is from the folder that the script is called from, and not from the root" 1 "forbidden pattern in content: notes.txt:1"
reset_tree

# A binary file that matches is told by its place: git grep prints "Binary file <path> matches" for it, with no NUL after it, so the line is
# in front of the path of the next hit, or is the last of the output. A name with a pattern in it is not printed, the others are.
printf 'bin\000 has zz-plain-zz\n' > "a-zz-plain-zz.bin"; printf 'bin\000 has zz-plain-zz\n' > "b-zz-plain-zz.bin"
printf 'bin\000 has zz-plain-zz\n' > "c-bin.dat"; printf 'has zz-plain-zz here\n' > "d.txt"; printf 'bin\000 has zz-plain-zz\n' > "e-bin.dat"
printf 'has zz-plain-zz here\n' > "f-zz-plain-zz.txt"; printf 'bin\000 has zz-plain-zz\n' > "z-zz-plain-zz.bin"
git add a-zz-plain-zz.bin b-zz-plain-zz.bin c-bin.dat d.txt e-bin.dat f-zz-plain-zz.txt z-zz-plain-zz.bin
for call in --staged --all; do
    HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh $call
    check "$call: a binary file is found" 1 "forbidden pattern in content: c-bin.dat"
    check "$call: and the one after it, in the same output" 1 "forbidden pattern in content: e-bin.dat"
    check "$call: and a text file between binary files, with its line" 1 "forbidden pattern in content: d.txt:1"
    check "$call: and a binary file whose name has a pattern, by its place" 1 "forbidden pattern in content: (a name with a forbidden pattern; it is not printed)"
    check_count "$call: and each of the seven files is found once" "forbidden pattern in content" 7
    check_absent "$call: and the pattern is not in the output" "zz-plain-zz"
done
reset_tree
printf 'bin\000 has zz-plain-zz\n' > "a-bin.dat"; git add a-bin.dat
for call in --staged --all; do
    HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh $call
    check "$call: a binary file that is the only hit, and the last line of the output, is found" 1 "forbidden pattern in content: a-bin.dat"
    check_count "$call: and found once" "forbidden pattern in content" 1
done
reset_tree

# A text file whose name is the line that git grep prints for a binary file is a text file: its name and line are told.
printf 'has zz-plain-zz here\n' > "Binary file x matches"; printf 'has zz-plain-zz here\n' > "z.txt"; git add "Binary file x matches" z.txt
for call in --staged --all; do
    HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh $call
    check "$call: a text file named as a line for a binary file is told by its name and line" 1 "forbidden pattern in content: Binary file x matches:1"
    check_absent "$call: and the text of the line is not printed" "has zz-plain-zz"
    check "$call: and the file after it is found" 1 "forbidden pattern in content: z.txt:1"
done
reset_tree
printf 'has %s here\n' "$word" > "Binary file x matches"; git add "Binary file x matches"
for call in --staged --all; do
    HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh $call
    check "$call: and so for a tree line" 1 "forbidden pattern in content: Binary file x matches:1"
    check_absent "$call: and the word is not printed" "$word"
done
reset_tree

# A tracked file that .gitignore matches too is read by its own path and not as a glob: [1] and * in a name stand for themselves, so that
# a file that the glob would match too is not read a second time.
printf '\\[1\\].txt\na\\*b.txt\n' > .gitignore
printf 'has %s here\n' "$word" > "[1].txt"; printf 'has %s here\n' "$word" > "1.txt"
printf 'has %s here\n' "$word" > "a*b.txt"; printf 'has %s here\n' "$word" > "axb.txt"
git add -f "[1].txt" "a*b.txt"; git add .gitignore "1.txt" "axb.txt"
HATTAT_FORBIDDEN_PATTERNS=$tree_list run bash tools/check-forbidden.sh --all
check "--all reads a tracked and ignored file that has [1] in its name" 1 "forbidden pattern in content: [1].txt:1"
check "and one that has * in its name" 1 "forbidden pattern in content: a*b.txt:1"
check_count "and each of the four files is found once, none by the path of another" "forbidden pattern in content" 4
printf 'has zz-plain-zz here\n' | tee "[1].txt" "1.txt" "a*b.txt" "axb.txt" > /dev/null
HATTAT_FORBIDDEN_PATTERNS=zz-plain-zz run bash tools/check-forbidden.sh --all
check "and so for a line that is not a tree line: [1]" 1 "forbidden pattern in content: [1].txt:1"
check "and *" 1 "forbidden pattern in content: a*b.txt:1"
check_count "and each of the four files is found once" "forbidden pattern in content" 4
reset_tree

# --all reads the target of a link whose name has a double quote, a backslash or a tab in it: git ls-files quotes such a name, and a quoted
# name is not a path. A line that is not a tree line and a tree line both look at the target.
tab=$(printf '\t')
ln -s "/srv/$word/notes" 'l"k'; ln -s "/srv/$word/notes" 'l\k'; ln -s "/srv/$word/notes" "l${tab}k"; ln -s "/srv/$word/notes" 'plain-link'
git add 'l"k' 'l\k' "l${tab}k" plain-link
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --staged
    check_count "--staged: the four links are found once each, whatever their names" "forbidden pattern in symbolic link target" 4
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check "--all: a link with a double quote in its name has its target read" 1 "forbidden pattern in symbolic link target: l\"k"
    check "--all: and one with a backslash" 1 "forbidden pattern in symbolic link target: l\\k"
    check "--all: and one with a tab" 1 "forbidden pattern in symbolic link target: l${tab}k"
    check "--all: and one with a plain name" 1 "forbidden pattern in symbolic link target: plain-link"
    check_count "--all: and the four links are found once each" "forbidden pattern in symbolic link target" 4
done
git rm -q --cached 'l"k' 'l\k' "l${tab}k" plain-link
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check_count "--all: and the four links that are not tracked are found once each" "forbidden pattern in symbolic link target" 4
    check "--all: an untracked link with a double quote in its name has its target read" 1 "forbidden pattern in symbolic link target: l\"k"
done
reset_tree

# The same for a name with a control character in it: a newline, and the byte 1.
newline_link=$'l\nk'; control_link=$'l\001k'
ln -s "/srv/$word/notes" "$newline_link"; ln -s "/srv/$word/notes" "$control_link"
git add -- "$newline_link" "$control_link"
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --staged
    check_count "--staged: two links with a control character in their names are found once each" "forbidden pattern in symbolic link target" 2
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check_count "--all: and so by the scan of the tree" "forbidden pattern in symbolic link target" 2
    check "--all: the one with the byte 1 by its name" 1 "forbidden pattern in symbolic link target: $control_link"
done
git rm -q --cached -- "$newline_link" "$control_link"
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check_count "--all: and both when they are not tracked" "forbidden pattern in symbolic link target" 2
done
reset_tree

# --all reads the target of a link at the root whose name begins with "-": readlink would take the name for an option, print an error and
# print no target, and no target is no match. It is the same with a plain line and a tree line.
ln -s -- "/srv/$word/notes" -n; git add -- -n
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --staged
    check "--staged: a link named -n at the root has its target read" 1 "forbidden pattern in symbolic link target: -n"
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check "--all: and so does the scan of the tree" 1 "forbidden pattern in symbolic link target: -n"
    check_absent "--all: and readlink does not take the name for an option" "readlink:"
done
git rm -q --cached -- -n
for list in "$word" "$tree_list"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --all
    check "--all: a link named -n that is not tracked has its target read" 1 "forbidden pattern in symbolic link target: -n"
done
reset_tree

# The name of a link that has a word with characters that are not ASCII, whose target has it too, is not printed in the octal form that git
# gives by default either: printable would not know the word in "zz-\303\266-zz". The word is in the name by a plain line, or by a tree line
# alone while the target matches a plain line.
umlaut_word="zz-$(printf '\303\266')-zz"
ln -s "/srv/$umlaut_word/notes" "$umlaut_word"; git add "$umlaut_word"
for list in "$umlaut_word" "$umlaut_word"$'\n'"zz-plain-zz"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --staged
    check "--staged: a link with a non-ASCII word in its name and target is found" 1 "symbolic link target: (a name with a forbidden pattern; it is not printed)"
    check_absent "--staged: and its name is not printed in the octal form" '\303'
    check_absent "--staged: nor as it is" "$umlaut_word"
done
git rm -q --cached "$umlaut_word"; reset_tree
ln -s "/srv/zz-plain-zz/notes" "$umlaut_word"; git add "$umlaut_word"
HATTAT_FORBIDDEN_PATTERNS="zz-plain-zz"$'\n'"tree => $umlaut_word" run bash tools/check-forbidden.sh --staged
check "--staged: a link with the word only in a tree line is found by its target" 1 "symbolic link target: (a name with a forbidden pattern; it is not printed)"
check_absent "--staged: and its name is not printed in the octal form either" '\303'
reset_tree

ln -s "/srv/$umlaut_word/notes" "$umlaut_word"; git add "$umlaut_word"
base=$(git rev-parse HEAD)
commit_unchecked "docs: add a link"
for list in "$umlaut_word" "$umlaut_word"$'\n'"zz-plain-zz"; do
    HATTAT_FORBIDDEN_PATTERNS=$list run bash tools/check-forbidden.sh --range "$base..HEAD"
    check "--range: a link whose name and target have a word that is not ASCII is found" 1 "forbidden pattern in symbolic link target:"
    check_absent "--range: and its name is not printed in the octal form" '\303'
    check_absent "--range: nor as it is" "$umlaut_word"
done
git reset -q --hard "$base"
ln -s "/srv/zz-plain-zz/notes" "$umlaut_word"; git add "$umlaut_word"
commit_unchecked "docs: add a link"
HATTAT_FORBIDDEN_PATTERNS="zz-plain-zz"$'\n'"tree => $umlaut_word" run bash tools/check-forbidden.sh --range "$base..HEAD"
check "--range: a link whose name has the word only in a tree line is found by its target" 1 "forbidden pattern in symbolic link target:"
check_absent "--range: and its name is not printed in the octal form either" '\303'
git reset -q --hard "$base"
reset_tree

# A scan of tree lines that git cannot carry out is not a clean result.
out=$(cd "$work/not-a-repository" && HATTAT_FORBIDDEN_PATTERNS=$tree_list bash "$repo/tools/check-forbidden.sh" --staged 2>&1); rc=$?
check "a git that fails makes the scan of tree lines fail with exit 2" 2 "the scan could not run: git grep failed with exit status"
check_absent "and the message has not the word" "$word"

if [ "$failures" -ne 0 ]; then
    echo "$failures case(s) failed"
    exit 1
fi
exit 0
