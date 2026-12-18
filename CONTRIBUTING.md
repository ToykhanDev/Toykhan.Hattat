# Contributing

Thank you for looking into Hattat. The project is young and its API is still moving, so please open an issue
before you start on anything larger than a small fix.

## Set up

You need the .NET SDK named in `global.json` and git with bash (Git Bash on Windows).

```bash
bash tools/setup-hooks.sh
```

This enables the hooks in `.githooks`. They run before every commit and check four things:

1. **Identity.** Commits must use a GitHub noreply address
   (`<id>+<login>@users.noreply.github.com`), so that no private address enters the public history.
2. **Branch.** There are no direct commits on `main`.
3. **File size.** New files above 1 MiB are rejected outside the test asset folders.
4. **Forbidden patterns.** A scan for text that must never be committed (names, domains, local paths, keys).
   The pattern list is deliberately kept outside the repository; `setup-hooks.sh` tells you how to point the
   hook at your own list.
   A line of the list is an extended regular expression, or `tree [!path ...] => expression`, which is looked for only in the
   files as they are now. The head of `tools/check-forbidden.sh` describes the format.

CI runs the same checks, so skipping the hooks does not skip the rules.

## Branches and pull requests

- Work on a branch and open a pull request against `main`.
- `main` is protected: changes land only through a pull request with green checks.
- History is not rewritten: no amend, rebase or force-push on a branch that has been pushed.

## Commit messages

```
type(scope): subject
```

- `type` is one of `feat`, `fix`, `perf`, `refactor`, `docs`, `test`, `build`, `ci`, `chore`.
- `scope` is optional, lower case.
- The header is ASCII, at most 72 characters.
- Everything in the repository is written in English: code, comments, documents and commit messages.
- Tool attribution lines (`Co-Authored-By`, `Generated with` and the like) are not used.

## Tests

```bash
bash tools/unicode/fetch.sh --tests   # the Unicode conformance test files; the tests that read them fail without them
dotnet test -c Release
bash tools/tests/hooks.test.sh
bash tools/tests/package.test.sh      # the package checker and the notes of a release; needs zip and unzip
```

Changes come with tests. Behaviour that must be identical on every platform is locked with golden files; a
change that alters a golden file explains why in the pull request.

Text is compared by code unit. Some overloads of xUnit's `Assert` compare strings by the current culture, which takes
a control character, the zero width space or the soft hyphen for nothing, so that two strings that differ only in such a
character are equal. In the tests, collections of strings are compared with `OrdinalAssert.Equal`, and
`Assert.Contains`, `Assert.DoesNotContain`, `Assert.StartsWith` and `Assert.EndsWith` are given `StringComparison.Ordinal`;
a test in `AssertOverloadsTests` fails for a call that is not.

## Unicode tables

The files `src/Toykhan.Hattat/Unicode/*.g.cs` are generated from the data files of the Unicode Character Database
(version 17.0.0); do not edit them by hand. `tools/unicode/fetch.sh` downloads the data files and checks each against
its SHA-256 digest in `tools/unicode/ucd-17.0.0.sha256`; `tools/unicode/generate.sh` writes the tables from them.
CI runs `generate.sh --check` and fails if the committed files differ from what the generator writes.

```bash
bash tools/unicode/fetch.sh          # add --tests for the conformance test files
bash tools/unicode/generate.sh       # after a change to the generator; --check only compares
bash tools/tests/unicode.test.sh     # tests of the two scripts; needs the data files from fetch.sh
```

## Packages and releases

Two NuGet packages come from this repository: `Toykhan.Hattat` (the library) and `Toykhan.Hattat.Reports` (the report engine, which depends on
the library). Both are of one version, and the reports are bound to the library by that exact version (`[<version>]`, not a lower bound), so a
newer library is never taken in for them.

```bash
dotnet pack src/Toykhan.Hattat -c Release -o artifacts/packages            # the library: a package and a symbols package
dotnet pack src/Toykhan.Hattat.Reports -c Release -o artifacts/packages    # the reports: a package and a symbols package
```

Three scripts look at the result:

```bash
bash tools/check-package.sh artifacts/packages                              # both packages: what is in each, its license and dependencies, one version
bash tools/smoke-test-package.sh artifacts/packages net10.0                 # installs them in a project of their own and makes a PDF
bash tools/check-licenses.sh                                                # after "dotnet restore": the licenses of the direct dependencies of both projects
```

`check-package.sh` knows a package by its id. The library has the Unicode license text and the notices of third parties; the reports have neither
(no third-party code and no table is in them) and depend on `Toykhan.Hattat` alone. A single package can be given as well, or the two as two
arguments. The smoke test takes the packages from the folder, and nothing named `Toykhan.Hattat*` from anywhere else.

The version comes from `version.json`; a build of a tag `vX.Y.Z` (or `vX.Y.Z-alpha.1`) has exactly that version, and any other build has a suffix
with the commit (`0.3.0-alpha.1.g<commit>`). A release is made by a maintainer who pushes such a tag on a commit of `main`:
`.github/workflows/release.yml` builds, tests and packs both packages, and publishes them to nuget.org (the library first, then the reports) only
after a maintainer has approved the job. A version with a hyphen is a prerelease, and its GitHub release is marked as one. Nothing is published from
a pull request.

## Dependencies

Packages that the library depends on directly must be MIT licensed, and CI checks this. Tools used only for
building and testing may carry another permissive license. Please discuss a new dependency in an issue first.

## Test data

Sample documents and test data are invented and labelled as such. Do not add real documents, logos, names or
data that belong to a company or a person.

The invented theme of the examples and the tests is one bookshop (Hattat Books) with its books and its orders. No real
place, company or person is named in it. `SampleDataTests` fails for a number that passes the check digit of an ISBN, with the
word ISBN before it or as ten digits in four hyphenated groups, because that may be the number of a real book. It looks at the
files that git tracks (at all the files of the folder, but for what a build makes, where git cannot say which they are). A list of
words that a sample may not have is kept outside the repository, and `tools/check-forbidden.sh` applies it in the pre-commit hook
and in CI.

## License of contributions

By contributing you agree that your contribution is licensed under the [MIT License](LICENSE).

## Conduct

This project follows the [Contributor Covenant](CODE_OF_CONDUCT.md).
