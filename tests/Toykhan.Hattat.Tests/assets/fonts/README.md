# Test fonts

These fonts are used only by the tests. They are not part of the library package.

The three Noto fonts are licensed under the SIL Open Font License 1.1, see [OFL.txt](OFL.txt); none of the
upstream license files declares a Reserved Font Name. DejaVu Sans is distributed under its own permissive
license, see [DejaVu-LICENSE.txt](DejaVu-LICENSE.txt), and is included unmodified.

| File | Outlines | Units per em | Source |
| --- | --- | --- | --- |
| `NotoSans-Regular.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `NotoSansArabic-Regular.ttf` | TrueType | 1000 | Unmodified from the Noto project |
| `HattatTestCJK-Regular.otf` | CFF | 1000 | Subset of Noto Sans CJK SC Regular, made for these tests |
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

A modified version: a subset that keeps only the characters the tests draw, so that the repository does not
carry a 16 MB font.

- Original: <https://github.com/notofonts/noto-cjk/blob/Sans2.004/Sans/OTF/SimplifiedChinese/NotoSansCJKsc-Regular.otf>
- Tag: `Sans2.004`
- SHA-256 of the original: `2c76254f6fc379fddfce0a7e84fb5385bb135d3e399294f6eeb6680d0365b74b`
- Made with fonttools 4.69.1:

```bash
pyftsubset NotoSansCJKsc-Regular.otf \
  --text="中文货物舱单上海港，。、" \
  --unicodes="U+0020-007E" \
  --notdef-outline \
  --output-file=HattatTestCJK-Regular.otf
```

The subset is renamed on disk only; its internal name table is left as the subsetter wrote it.
