# Changelog

All notable changes to this project are recorded in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Before 1.0 the API may change between minor versions.

## [Unreleased]

### Added

- Repository skeleton, commit hooks and CI on eight systems (Linux glibc and musl, Windows, macOS; x64 and arm64).
- Internal building blocks for the first gate: font loading from application-supplied bytes, font subsetting
  that keeps glyph ids, single-direction shaping, and drawing of glyph runs with their source text.
- First-gate report (`docs/design/first-gate.md`) and notes on PDF text extraction
  (`docs/pdf-text-extraction.md`).

Nothing is published yet and there is no public API apart from `HattatFontException`.
