# Security policy

## Supported versions

Hattat is in pre-release. Only the latest published version receives security fixes.

## Reporting a vulnerability

Please do not open a public issue for a security problem.

Report it privately through GitHub: open the **Security** tab of this repository and choose
**Report a vulnerability**. This creates a private advisory that only the maintainers can see.

Include what you can of the following:

- the version or commit you used,
- the operating system and .NET version,
- a minimal input (document, font or template) that shows the problem,
- what you expected and what happened.

You will get an acknowledgement in the advisory thread. Fixes are released as a new version and credited in the
changelog unless you ask otherwise.

## Scope

Hattat reads fonts, images, SVG files and report templates that an application hands to it. Crashes, hangs,
out-of-bounds reads or code execution caused by such input are in scope. Scripts inside SVG files are never
executed; a way to make that happen is in scope.
