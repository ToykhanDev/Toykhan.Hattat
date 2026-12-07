# Third-party notices

Hattat is licensed under the MIT License (see [LICENSE](LICENSE)).

This file lists the third-party components that Hattat depends on or redistributes, with their licenses. The
license texts are kept in the [LICENSES](LICENSES) directory.

## Runtime dependencies

These NuGet packages are referenced by the library. Each declares the MIT license expression, and CI verifies
that on every change (`tools/check-licenses.sh`).

| Package | Version | Use | License |
| --- | --- | --- | --- |
| SkiaSharp | 4.153.1 | Drawing to PDF and to page images | MIT |
| SkiaSharp.NativeAssets.Linux.NoDependencies | 4.153.1 | Native Skia library for Linux without system dependencies | MIT |
| HarfBuzzSharp | 14.2.1.301 | Text shaping and font subsetting | MIT |
| HarfBuzzSharp.NativeAssets.Linux | 14.2.1.301 | Native HarfBuzz library for Linux | MIT |

SkiaSharp and HarfBuzzSharp bring the native asset packages for Windows and macOS with them; those carry the
same license and notices.

License text: [LICENSES/SkiaSharp-HarfBuzzSharp-LICENSE.txt](LICENSES/SkiaSharp-HarfBuzzSharp-LICENSE.txt).

## Native libraries inside those packages

The native binaries contain Skia, HarfBuzz, FreeType and several compression and image libraries, each under
its own permissive license. Their notices are reproduced unchanged from the packages' own
`THIRD-PARTY-NOTICES.txt` (identical in the SkiaSharp and HarfBuzzSharp native packages):
[LICENSES/SkiaSharp-HarfBuzzSharp-native-THIRD-PARTY-NOTICES.txt](LICENSES/SkiaSharp-HarfBuzzSharp-native-THIRD-PARTY-NOTICES.txt).

## Build and test tools

Not shipped with the library.

| Tool | Use | License |
| --- | --- | --- |
| Nerdbank.GitVersioning | Version numbers from git history | MIT |
| xunit, xunit.runner.visualstudio | Test framework | Apache-2.0 |
| Microsoft.NET.Test.Sdk | Test host | MIT |
| PdfPig | Reading produced PDF files back in tests | Apache-2.0 |

## Test fonts

Used only by the tests; not shipped with the library. Sources, versions and checksums are recorded in
[tests/Toykhan.Hattat.Tests/assets/fonts/README.md](tests/Toykhan.Hattat.Tests/assets/fonts/README.md).

| Font | License |
| --- | --- |
| Noto Sans Regular | SIL Open Font License 1.1 |
| Noto Sans Arabic Regular | SIL Open Font License 1.1 |
| Subset of Noto Sans CJK SC Regular (`HattatTestCJK-Regular.otf`) | SIL Open Font License 1.1 |
| DejaVu Sans | DejaVu Fonts License (Bitstream Vera license and public domain) |

License texts: [OFL.txt](tests/Toykhan.Hattat.Tests/assets/fonts/OFL.txt) and
[DejaVu-LICENSE.txt](tests/Toykhan.Hattat.Tests/assets/fonts/DejaVu-LICENSE.txt).
