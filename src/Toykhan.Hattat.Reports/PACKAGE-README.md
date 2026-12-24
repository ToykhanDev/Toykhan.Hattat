# Toykhan.Hattat.Reports

A banded report engine for [Toykhan.Hattat](https://www.nuget.org/packages/Toykhan.Hattat): a template of sections and elements,
and rows of data, become a paginated PDF document.

**Version 0.3, a first preview. The API may still change before 1.0.**

## Install

```
dotnet add package Toykhan.Hattat.Reports --prerelease
```

(`--prerelease` is needed while the version is a preview. The package depends on `Toykhan.Hattat` of the same version, and brings it.)

## A first report

The template is a C# object (`ReportTemplate`). It is checked before any row is read, and every error is reported with its path
(`Sections[2].Elements[5]`) in one `ReportTemplateException`. A report is a template, the data (`ReportData`) and the options (`ReportOptions`), and
the result is a `Document` of `Toykhan.Hattat`, saved as any other. The options can also give the title, the author and the other information of the PDF. The shop, the names and the figures in the examples are invented. The example needs
`using Toykhan.Hattat;` and `using Toykhan.Hattat.Reports;`:

<!-- sample: reports-package-readme -->
```csharp
// fontFolder is the folder that holds the font files, and outputFolder is where the file is written.
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

// A template with one section, the detail, which is printed once for each row of the data.
var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };
var template = new ReportTemplate
{
    PageSize = PageSize.A5,
    MarginLeft = Length.Mm(15),
    MarginTop = Length.Mm(15),
    MarginRight = Length.Mm(15),
    MarginBottom = Length.Mm(15),
    Sections =
    [
        new ReportSection
        {
            Kind = ReportSectionKind.Detail,
            Height = Length.Mm(7),
            Elements = [new ColumnElement { Column = "title", Width = Length.Mm(105), Height = Length.Mm(6), Style = style }],
        },
    ],
};
var data = new ReportData(["title"], [["Atlas of Quiet Harbours"], ["Bread and Binding"]]);

var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
using var pdf = File.Create(Path.Combine(outputFolder, "books.pdf"));
result.Document.SavePdf(pdf);
```

The guide to sections, data, groups, growth, pages, pictures and warnings is [docs/reports.md](https://github.com/ToykhanDev/Toykhan.Hattat/blob/main/docs/reports.md).
