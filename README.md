# Hattat

Hattat is an MIT-licensed .NET library that produces PDF documents and page images. It lays out multilingual
text itself (Latin, Arabic, Hebrew, Chinese and others in the same line), and it includes a banded report
engine that turns a template and rows of data into a paginated document.

*Hattat* is the Turkish word for a calligrapher.

## Status

**Pre-release. Nothing is published yet and the API will change.**

The first gate is passed: on all eight supported systems, text drawn into a PDF is read back exactly, fonts
are embedded as subsets, and the native libraries load without any system package. The results are in
[docs/design/first-gate.md](docs/design/first-gate.md). Work on version 0.1 comes next.

## Why it exists

- **A license without conditions.** Hattat and the NuGet packages it depends on directly are MIT licensed. There
  is no revenue threshold, no developer count and no separate commercial edition.
- **Text that is right in every script.** A field may receive data in any language. Bidirectional text, line
  breaking, script itemization and font fallback are implemented in this library and measured against the
  conformance files that Unicode publishes. A missing glyph is reported; it is never silently dropped.
- **The same layout on every system.** The application supplies the fonts; system fonts are off by default.
  The same input gives the same pages on Linux, Windows and macOS.
- **Banded reports.** Report header, page header, group headers and footers, detail and footers; grouping,
  sorting, aggregates, rows that grow with their content, and pagination.

## Roadmap

| Version | Contents |
| --- | --- |
| First gate (done) | Proof of the four technical criteria on every supported platform. No release. |
| 0.1 | Text layout that passes the Unicode conformance tests, documents built in code, PDF and image output |
| 0.2 | Images, an SVG subset, links, document metadata |
| 0.3 | Banded report engine and the template format |
| 1.0 | Stable API |

There are no target dates. Each step is released when it is done.

The design is described in [docs/design/overview.md](docs/design/overview.md). How text is recorded in the PDF,
and how readers differ, is in [docs/pdf-text-extraction.md](docs/pdf-text-extraction.md).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md). Security problems are reported privately, see [SECURITY.md](SECURITY.md).

## License

[MIT](LICENSE). Third-party components are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
