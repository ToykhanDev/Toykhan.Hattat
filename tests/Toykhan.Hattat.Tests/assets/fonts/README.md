# Test fonts

These fonts are used only by the tests. They are not part of the library package.

The Noto fonts, and the subsets made from them, are licensed under the SIL Open Font License 1.1, see
[OFL.txt](OFL.txt); none of the upstream license files declares a Reserved Font Name. DejaVu Sans is distributed
under its own permissive license, see [DejaVu-LICENSE.txt](DejaVu-LICENSE.txt), and is included unmodified.

| File | Outlines | Units per em | Source |
| --- | --- | --- | --- |
| `NotoSans-Regular.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `NotoSans-Bold.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `NotoSans-Italic.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `NotoSansArabic-Regular.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `HattatTestCJK-Regular.otf` | CFF | 1000 | Subset of Noto Sans CJK SC Regular, made for these tests |
| `HattatTestVariable.ttf` | TrueType, variable | 1000 | Subset of the Noto Sans variable font (ASCII only), made for these tests |
| `DejaVuSans.ttf` | TrueType | 2048 | Unmodified from the DejaVu project |

Two Arabic fonts are kept on purpose, because they exercise different cases:

- Noto Sans Arabic draws many letters as a base glyph plus separate dot glyphs (several glyphs for one
  character) and shapes lam-alef as two glyphs.
- DejaVu Sans has true lam-alef ligature glyphs (one glyph for two characters). Fonts of this kind are common
  among system fonts, and the ligature is the hard case for reading text back from a PDF.

## NotoSans-Regular.ttf

- Release: <https://github.com/notofonts/latin-greek-cyrillic/releases/tag/NotoSans-v2.015>
- Archive: `NotoSans-v2.015.zip`, SHA-256 `0c34df072a3fa7efbb7cbf34950e1f971a4447cffe365d3a359e2d4089b958f5`
- File inside the archive: `NotoSans/hinted/ttf/NotoSans-Regular.ttf`
- SHA-256 of the file: `478c558ea716033cd60c03438f628dfa75694dcf6b5f6d505a2f05fd2b4f3823`

## NotoSans-Bold.ttf and NotoSans-Italic.ttf

Both come from the archive of `NotoSans-Regular.ttf` above, from the same folder. Together with the Regular file they
give the tests the weight and style choices of one family (400 upright, 700 upright, 400 italic).

- Release: <https://github.com/notofonts/latin-greek-cyrillic/releases/tag/NotoSans-v2.015>
- Archive: `NotoSans-v2.015.zip`, SHA-256 `0c34df072a3fa7efbb7cbf34950e1f971a4447cffe365d3a359e2d4089b958f5`
- File inside the archive: `NotoSans/hinted/ttf/NotoSans-Bold.ttf`
- SHA-256 of the file: `1df075a380fc7cb898acf64c1f7b3b4dd780de3caa860178bf929de35817a913`
- File inside the archive: `NotoSans/hinted/ttf/NotoSans-Italic.ttf`
- SHA-256 of the file: `467e3f89eeca4108bb8710a2b9e0cf2281ac56d5b0609211a83776d0505eecb5`

## NotoSansArabic-Regular.ttf

- Release: <https://github.com/notofonts/arabic/releases/tag/NotoSansArabic-v2.013>
- Archive: `NotoSansArabic-v2.013.zip`, SHA-256 `1301aceaea84c501cf2e6dcfb3182e2328c8eae5725817fcb239672bda7154f1`
- File inside the archive: `NotoSansArabic/hinted/ttf/NotoSansArabic-Regular.ttf`
- SHA-256 of the file: `bdff3e5659d67e67def05b33f749683b9376ae819d65d3dd62ac4640b3aaef48`

## DejaVuSans.ttf

- Release: <https://github.com/dejavu-fonts/dejavu-fonts/releases/tag/version_2_37>
- Archive: `dejavu-fonts-ttf-2.37.zip`, SHA-256 `7576310b219e04159d35ff61dd4a4ec4cdba4f35c00e002a136f00e96a908b0a`
- File inside the archive: `dejavu-fonts-ttf-2.37/ttf/DejaVuSans.ttf`
- SHA-256 of the file: `7da195a74c55bef988d0d48f9508bd5d849425c1770dba5d7bfc6ce9ed848954`

## HattatTestCJK-Regular.otf

A modified version: a subset that keeps only the characters the tests draw (and a few that earlier test texts
drew, see below), so that the repository does not carry a 16 MB font.

- Original: <https://github.com/notofonts/noto-cjk/blob/Sans2.004/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf>
- Tag: `Sans2.004`
- SHA-256 of the original: `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`
- Made with fonttools 4.69.1:

```bash
pyftsubset NotoSansCJKsc-Regular.otf \
  --unicodes="U+0020-007E,U+3001,U+3002,U+4E0A,U+4E2D,U+5355,U+6587,U+6D77,U+6E2F,U+7269,U+8231,U+8D27,U+FF0C" \
  --notdef-outline \
  --output-file=HattatTestCJK-Regular.otf
```

The code points are the printable ASCII range, the ideographic comma and full stop (U+3001, U+3002), the fullwidth
comma (U+FF0C) and nine ideographs. The `cmap` table of the file lists these 107 code points and no others. The tests
draw five of the ideographs (U+4E0A, U+4E2D, U+5355, U+6587 and U+7269). The other four (U+6D77, U+6E2F, U+8231 and
U+8D27) were drawn by earlier test texts and stay in the file, which is not made again for them.

The subset is renamed on disk only; its internal name table is left as the subsetter wrote it.

## HattatTestVariable.ttf

A modified version: a subset of the variable Noto Sans font that keeps only the ASCII range, so that the repository
does not carry a 1.5 MB font. All variation tables are kept (`fvar`, `gvar`, `avar`, `HVAR`, `MVAR` and `STAT`), so
the file is still a variable font with a weight axis and a width axis. It exists to test what happens when an
application registers a variable font.

Its names are those of the original, so its family is `Noto Sans` with weight class 400 and no italic, the same
as `NotoSans-Regular.ttf`: a collection that already holds the Regular file takes it for the same face.

- Release: <https://github.com/notofonts/latin-greek-cyrillic/releases/tag/NotoSans-v2.015>
- Archive: `NotoSans-v2.015.zip`, SHA-256 `0c34df072a3fa7efbb7cbf34950e1f971a4447cffe365d3a359e2d4089b958f5`
- File inside the archive: `NotoSans/unhinted/variable-ttf/NotoSans[wdth,wght].ttf`
- SHA-256 of the original: `511cc04b442ffcc3b24d65c2cc780bdffaf482b20ba0aebdc8f27b37017ff0f5`
- Made with fonttools 4.69.1:

```bash
pyftsubset "NotoSans[wdth,wght].ttf" \
  --unicodes="U+0020-007E" \
  --notdef-outline \
  --name-IDs="*" \
  --output-file=HattatTestVariable.ttf
```

- SHA-256 of the result: `8f50c33868a17443111165f6596676a514a6b1b45e7ad84d84fa5c0ab6bd909b` (the subsetter's output
  can differ between fonttools versions; the file in this folder is the one the tests were written against)
