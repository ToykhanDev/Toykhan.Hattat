# Reports

The package `Toykhan.Hattat.Reports` makes a paginated document from a template and rows of data. The template says what
each page holds: a header and a footer on every page, the rows grouped by up to three columns, and one section for each
row. The result is a `Document` of `Toykhan.Hattat`, so it is saved and drawn as any other document (see
[PDF files and page images](output.md)).

The package is a separate package of the same version as `Toykhan.Hattat`, and it depends on that version exactly. While the
version is a preview, the install needs `--prerelease`:

```
dotnet add package Toykhan.Hattat.Reports --prerelease
```

**Version 0.3, a first preview. The API may still change before 1.0.**

The shop, the names and the figures in the examples are invented. The examples need `using Toykhan.Hattat;` and
`using Toykhan.Hattat.Reports;` (the one on [formats](#values-and-formats) also needs `using System.Globalization;`), and they read
`fontFolder` and `outputFolder` as the folder of your font files and the folder to write to. The code of every example is compiled and run
by the tests of the repository, so it is code that works.

## A first report

A report is made of three things: a template (`ReportTemplate`), which says what is printed and where; the data (`ReportData`), the names of the
columns and the rows; and the options (`ReportOptions`), of which only the fonts are required. This is the smallest useful one, a list with a line
for each row:

<!-- sample: report-list -->
```csharp
// The fonts are those of the application, as for a document: a report is laid out with them.
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");
var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

// The template: an A5 page with margins of 15 mm, and one section, the detail, which is printed once for each row.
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
            Elements =
            [
                new ColumnElement { Column = "title", Width = Length.Mm(80), Height = Length.Mm(6), Style = style },
                new ColumnElement
                {
                    Column = "copies",
                    X = Length.Mm(85),
                    Width = Length.Mm(20),
                    Height = Length.Mm(6),
                    Style = style,
                    Align = TextAlign.Right,
                },
            ],
        },
    ],
};

// The data: the names of the columns, and a row for each book with a value for each column, in the order of the columns.
var data = new ReportData(
    ["title", "copies"],
    [
        ["Atlas of Quiet Harbours", 2],
        ["Bread and Binding", 1],
        ["Clockwork Orchard", 3],
    ]);

// Render checks the template, reads the rows once and gives a document, which is saved as any other.
var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
using (var pdf = File.Create(Path.Combine(outputFolder, "books.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

`Report.Render` gives a `ReportResult`. Its `Document` is saved and drawn as any other document, and its `Warnings` say what the report has to say
about its data and its template (see [Warnings and errors](#warnings-and-errors)). The rest of this page tells what each part of a template does.

## The template

A report is designed as a `ReportTemplate`. It holds the size of the page and its four margins, the groups (`Groups`, at
most three, the outermost first), the sort keys (`Sorting`) and the sections (`Sections`). A template does not change once
it is made, so one template can serve any number of reports, also at the same time.

`Report.Render` is given the template, the data and `ReportOptions`. Of the options, `Fonts` is the only one that is required: it is the
`FontCollection` that every text is laid out with and that the template is checked against (a family that is not in it is an error of the
template). The collection is frozen when the template is checked. The other options are told below, where they are used.

`Report.Render` checks the whole template before it reads a row. All the errors are reported at once, in the order of the
template, in a `ReportTemplateException`. Each error has a path, such as `Sections[2].Elements[5]`. The same template
always gives the same errors in the same order.

The check refuses, among other things:

- a section kind that is used twice for the same group level;
- a group level below 1, or above the number of groups;
- a width, height or margin that is not right (a size is above 0, a margin is 0 or more, and the content area of the page is positive);
- an element that lies outside its section;
- an empty column name, parameter name or pattern;
- a text style whose font family is not registered in the fonts of the report, or whose size or weight `TextStyle` does not allow;
- a date pattern that reads the time zone of the machine (the standard pattern `U` and the custom specifier `z` outside quotes);
- `StartOnNewPage` on a section other than a group header or a detail;
- `RepeatOnEveryPage` on a section other than a group header;
- an aggregate in a detail;
- `StretchToSection` on a horizontal line.

## Sections

Each section has a kind, which says what it is for.

| Kind | Printed |
| --- | --- |
| `ReportHeader` | Once, at the start of the report, before everything else. |
| `PageHeader` | At the top of every page. |
| `GroupHeader` | Before the first row of a group. It has a group level: 1 for the outermost group. |
| `Detail` | Once for each row. |
| `GroupFooter` | After the last row of a group. It has a group level: 1 for the outermost group. |
| `ReportFooter` | Once, at the end of the report, after everything else. |
| `PageFooter` | At the bottom of every page. |

A template has at most one section for each pair of kind and group level. The group level of the other kinds is 0. The
order of `Sections` does not change the output.

A section has these properties:

- `Height`: the height it is designed with. A section with elements that grow is printed higher when they grow.
- `Print`: a section whose `Print` is false is not printed. It is still checked.
- `StartOnNewPage`: a new page is started before the section.
- `RepeatOnEveryPage`: a group header that is printed again at the top of each page that the group goes on to.
- `Elements`: the elements, in the order in which they are drawn. A later element is drawn over an earlier one.

## Elements

Each element has an `X` and a `Y`. `X` is the distance of its left edge from the left edge of the content area of the page.
`Y` is the distance of its top edge from the top edge of its section. An element lies inside its section.

| Element | What it prints |
| --- | --- |
| `StaticTextElement` | A text that is the same in every report (`Text`). A line end in it starts a new line. |
| `ColumnElement` | The value of a column (`Column`). `Format` says how a number or a date is written. |
| `ParameterElement` | The value of a parameter of the report (`Name`). |
| `AggregateElement` | A `Sum` or a `Count` of the rows that the section covers (`Function`, `Column`). |
| `PageNumberElement` | The page number and the number of pages, in `Pattern`. The default is `{page} / {pages}`. |
| `LineElement` | A horizontal or a vertical line. |
| `RectangleElement` | A rectangle, filled, outlined or both. |
| `ImageElement` | A PNG, JPEG or WebP picture, or an SVG drawing (see [Images](#images)). |

A text element is a box with a designed `Width` and `Height`, both above 0. It has a `Style`, and its lines are set by
`Align`, `Direction`, `VerticalAlign` (`Top` by default, or `Middle`), `Background`, `CanGrow` and `MaxLines`. A page header,
a page footer and a page number cannot grow.

- `MaxLines` is the most lines that the box prints, 1 or more (null is no limit). No box prints more lines than it says, whether it
  grows or not.
- A box that does not grow still prints at least one line, even when the first line is higher than the designed height of the box.
- `Background` is the colour that the box is filled with before its text. When the box has grown, the fill covers the grown box, not only
  the designed height. The default is transparent.
- `Underline` and `Strikethrough` of a `Style` draw a line under the text or through it, in the colour of the text, without any change to the
  layout (see [Underlined and struck through text](lines-and-links.md#underlined-and-struck-through-text)).

A vertical line or a rectangle with `StretchToSection` keeps its top edge, moved down by the shift of the elements above it, and its
bottom edge moves down by the amount that the section grows. So the bottom edge keeps the distance from the bottom of the section that
it was designed with. It does not push other elements, and it may stand over them. A horizontal line cannot do this.

**Lines and rectangles.** A `LineElement` needs a `Length`, above 0, and a `Thickness`, 0 or more; there is no default for either. `Orientation`
is `Horizontal` (the default) or `Vertical`. A horizontal line is `Length` wide and `Thickness` high, a vertical line is `Length` high and
`Thickness` wide, and `X` and `Y` are the top left corner of the rectangle that the line covers. `Color` is black by default. A `RectangleElement`
needs a `Width` and a `Height`, both above 0. Its `Fill` (the inside) and its `Stroke` (the outline) are fully transparent by default, so a
rectangle that is given only its size prints nothing, and no warning says so. `StrokeWidth` is the width of the outline, which is drawn inside
the rectangle, and it is 0 by default, so a `Stroke` alone prints nothing either (and no warning says so): give the rectangle a `Fill`, or a `Stroke`
with a `StrokeWidth` above 0, or both. The example [below](#a-report-of-orders) has a grey rectangle behind the head of an
order, and a vertical line between its labels and its values, and both stretch with the head.

**Dashed and dotted.** `LineElement.Pattern` and `RectangleElement.StrokePattern` are `LinePattern.Solid` by default; `LinePattern.Dashed`,
`LinePattern.Dotted` and `LinePattern.Custom` make dashed and dotted lines and outlines, as on a page of a document. A horizontal line starts its
pattern at its left end, a vertical one at its top. A dashed outline has its corners filled, and each side starts and ends with a gap.

A line may not be made of more than 100,000 dashes, and the check of the template says so before any row is read. A horizontal line is tried at its
`Length`, and the top and bottom sides of an outline at the width of the rectangle. A vertical line and the left and right sides of an outline can
grow with their section, so they are tried at the height of the page of the template, and a vertical line or side of a pattern is not drawn longer
than that: what is below is off the page.

A dotted or finely dashed outline around every row has a price: the outline is written into the file dash by dash, so a long report takes
noticeably more time and its PDF is many times larger than with a solid outline. Both grow with the number of rows.

**A rule that runs through several sections.** A vertical line in each of several sections that lie one under the other is one rule to the
reader, such as the line between the columns of a table. Drawn as separate lines, the place where one ends and the next begins is rarely on a
pixel of the page, and the row of pixels there is paler than the rest, so such lines are drawn as one. An opaque vertical line goes on from an
earlier one of the same page that has the same `X`, `Thickness`, `Color` and `Pattern`, when it begins where the earlier one ends or one unit
(1/65,536 pt) below it: the rounding of a design in millimetres can leave that gap. A larger gap, or any overlap, is not a join, and lines of
different pages never join. A line that is not opaque is drawn as it is. The pattern of a rule that is drawn as one line starts once, at its top;
each part of a rule that is cut, and the line of each page, starts it again.

Only the line is moved: every other element is drawn where the template puts it. In its own section, what lies under each line stays under it and
what lies over it stays over it: a fill, text background or picture that crosses it or lies wholly inside it, a line or an outline that overlaps it
or comes within a point of its side, and the letters of a text that has no background. Letters are taken a printed line at a time, from its first
letter to its last and from its highest ink to its lowest: a letter that hangs or rises to the rule anywhere on the line counts as crossing
it, also where the rule passes under other letters of the line. Other paint that only reaches the side of the line, as the cells of a table
do (up to a point away, or over it by no more than half its thickness or a point, whichever is less), is drawn before it, so it is the same
in every row. Where no place keeps all of that (a black line after the column in one section, a fill before it in the next), the rule is cut
in the fewest places.

## Data

`ReportData` holds the names of the columns and the rows. Each row has a value for each column, in the order of the
columns. A value that is null or `DBNull` is empty.

- A column is found by its name. The name is compared exactly: the case of the letters counts, and no culture is read.
  Two columns may not have the same name, and a name may not be empty.
- The rows are read once, by `Report.Render`, after the template has been checked. If a row has a different number of values than the data has
  columns, the report stops with a `ReportDataException`. That exception gives the number of the row and, when a value is missing, the name of
  the first column that has no value. It never gives a value.
- A column that the template uses but the data does not have is printed empty, with a `MissingColumn` warning. A
  parameter that the template uses but `ReportOptions.Parameters` does not have is printed empty, with a `MissingParameter`
  warning. These two warnings are given once for each name, not once for each element that uses it; the place of the warning is the
  first one that met the name.
- A column of `Groups` or of `Sorting` that the data does not have is empty in every row, and gives a `MissingColumn` warning. All the rows
  are then equal in that key, so with a group column that is missing all the rows are in one group, and a sort column that is missing
  does not change the order. The warning is the same one as for an element that uses that name: one for the name, with the place that met it first.

### Order and groups

The rows are put in order by the group columns first, the outermost group first. Then they are put in order by the
`Sorting` keys. Rows that are equal keep the order in which the data gives them.

- A `ReportSortKey` names a column. The smallest value comes first, unless `Descending` is true. A column may be a key only once across
  `Groups` and `Sorting` together; a second use is an error of the template.
- Values of different kinds are ordered as follows: empty, then logical values, then numbers, then dates, then text.
- Numbers are compared as decimal numbers, so 1, 1.0 and 1.00 are equal. A floating-point number is written with the
  fewest digits that read back as the same number. NaN is equal to itself and is smaller than every other number.
- Dates are compared and written with the date and time they carry. A time zone is not converted: a `DateTimeOffset` keeps
  its own clock reading.
- Text is compared with `ReportOptions.TextComparer`. Without one, it is compared by its UTF-16 code units. If the comparer
  says that two different texts are equal, they are one group and keep the order in which they came. A group is never split
  by two texts that the comparer calls equal.
- Other kinds of value are compared as text, written without a culture.

A group starts where the value of its column changes in the ordered rows. An empty value is a group of its own. When an
outer group starts, the inner groups start again.

### Values and formats

A column value comes from the row that the section stands for:

- in the report header, the first row of the report;
- in a group header, the first row of the group;
- in a detail, the row of the detail;
- in a group footer, the last row of the group;
- in the report footer, the last row of the report;
- in a page header, the row of the first section that is printed on that page;
- in a page footer, the row of the last section that is printed on that page.

Repeated headers do not count for the page header and the page footer.

An `AggregateElement` works on the rows that its section covers: the rows of the group in a group header or a group
footer, and all the rows in the other sections. An aggregate in a detail is an error of the template.

- `Sum` adds the numbers of the column. A value that is not a number, or is NaN or infinite, is left out, and a
  `NotANumber` warning is given. An empty value is left out without a warning. When no number is found, the sum is empty.
  The sum is worked out in decimal. A value or a sum that does not fit in decimal is a `ReportDataException`.
- `Count` counts the rows. With a column, it counts the values of that column that are not empty.

A number can be written with 0 to 10 decimals, with its thousands grouped, and a date can be written with a pattern
(`ReportFormat`). A field that the element does not give is taken from `ReportOptions.DefaultFormat`. If the default does
not give it either, a number is written with its own digits and without grouping, and a date is written with the short
date pattern of the culture, without the time.

A `Count` is a whole number, and the decimals of the default format are meant for amounts: the decimals of a count come only
from the `Format` of its element, and a count without them is written with its own digits (`1234`, never `1234.00`).
Its grouping and the date pattern are still taken from the default. This holds for the count of a column that the data does not
have, too: it is `0`, or `0.0` when the element says one decimal. A sum takes all three fields from the default as before.

The separators come from `ReportOptions.Culture`. When it is null, the invariant culture is used. The culture of the
thread is never read, so the same report is the same on every machine.

A value that is not a number or a date is written without these formats. A text is written as it is, and a boolean is `True` or
`False`. A `TimeOnly` is written as `10:30` when its seconds are zero, and as `10:30:45` when they are not (with the fraction after
the seconds, if there is one, and no zero at its end), so two times that differ by a second are two values. A `TimeSpan` and any other
kind of value, such as an enum, are written as their own text in the invariant culture (`01:30:00`, `Monday`). `DatePattern` is applied
to a `DateTime`, a `DateTimeOffset` and a `DateOnly`, and never to a `TimeOnly`: with the pattern `HH:mm:ss`, a `DateTime` is written
as `10:30:00` and a `TimeOnly` of the same time as `10:30`.

`ReportOptions.Formatter` may write a column, a parameter or an aggregate itself. The formatter is asked first. When it
returns null, the engine writes the value with its format. It is not asked for a column or a parameter that is missing (that gives a
warning and an empty value), for a static text, or for a page number. For an empty value it is asked, and `ReportValue.Value` is null.

The example below writes prices with two decimals and grouped thousands, dates with the pattern of the default format, and the numbers and dates as
the German culture writes them. It has a parameter, a total in the report footer and a formatter that writes a column of its own:

<!-- sample: report-formats -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");
var style = new TextStyle { FontFamily = "Noto Sans", Size = 10 };

var template = new ReportTemplate
{
    PageSize = PageSize.A5,
    MarginLeft = Length.Mm(15),
    MarginTop = Length.Mm(15),
    MarginRight = Length.Mm(15),
    MarginBottom = Length.Mm(15),
    Sections =
    [
        // A parameter is a value of the report that is not in the rows.
        new ReportSection
        {
            Kind = ReportSectionKind.ReportHeader,
            Height = Length.Mm(9),
            Elements = [new ParameterElement { Name = "shop", Width = Length.Mm(105), Height = Length.Mm(6), Style = style }],
        },
        new ReportSection
        {
            Kind = ReportSectionKind.Detail,
            Height = Length.Mm(7),
            Elements =
            [
                new ColumnElement { Column = "title", Width = Length.Mm(40), Height = Length.Mm(6), Style = style },
                new ColumnElement { Column = "placed", X = Length.Mm(42), Width = Length.Mm(22), Height = Length.Mm(6), Style = style },

                // The element says that the price has two decimals; the thousands are grouped because the default format says so.
                new ColumnElement
                {
                    Column = "price",
                    Format = new ReportFormat { Decimals = 2 },
                    X = Length.Mm(66),
                    Width = Length.Mm(18),
                    Height = Length.Mm(6),
                    Style = style,
                    Align = TextAlign.Right,
                },
                new ColumnElement { Column = "available", X = Length.Mm(86), Width = Length.Mm(19), Height = Length.Mm(6), Style = style },
            ],
        },
        new ReportSection
        {
            Kind = ReportSectionKind.ReportFooter,
            Height = Length.Mm(8),
            Elements =
            [
                new StaticTextElement { Text = "Total", Y = Length.Mm(2), Width = Length.Mm(45), Height = Length.Mm(6), Style = style },
                new AggregateElement
                {
                    Function = AggregateFunction.Sum,
                    Column = "price",
                    Format = new ReportFormat { Decimals = 2 },
                    X = Length.Mm(66),
                    Y = Length.Mm(2),
                    Width = Length.Mm(18),
                    Height = Length.Mm(6),
                    Style = style,
                    Align = TextAlign.Right,
                },
            ],
        },
    ],
};

var data = new ReportData(
    ["title", "placed", "price", "available"],
    [
        ["Atlas of Quiet Harbours", new DateOnly(2026, 3, 12), 12.5m, true],
        ["Island of Small Bells", new DateOnly(2026, 3, 14), 1234.5m, false],
    ]);

var result = Report.Render(
    template,
    data,
    new ReportOptions
    {
        Fonts = fonts,
        Parameters = new Dictionary<string, object?> { ["shop"] = "Harbourside Books" },

        // The separators come from the culture, never from the machine: the point groups the thousands and the comma starts the decimals.
        Culture = CultureInfo.GetCultureInfo("de-DE"),

        // What an element does not say is taken from the default format. A date is written with the pattern, and "/" is the date separator
        // of the culture.
        DefaultFormat = new ReportFormat { UseGrouping = true, DatePattern = "dd/MM/yyyy" },

        // The application may write a value itself. A text that it gives is printed as it is; null leaves the value to the engine.
        Formatter = value => value is { Source: ReportValueSource.Column, Name: "available" }
            ? ((bool?)value.Value == true ? "in stock" : "sold out")
            : null,
    });
using (var pdf = File.Create(Path.Combine(outputFolder, "prices.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

In the report, the first price is `12,50` and the second `1.234,50`, the dates are `12.03.2026` and `14.03.2026` (the `/` of a date pattern is the
separator of dates of the culture), the column `available` is written by the formatter as `in stock` and `sold out`, and the total is `1.247,00`.

## Growth of text

A text is printed line by line. A line end starts a new line (a carriage return and a line feed together count as one).
Leading spaces and spaces in a row are kept.

- A box that does not grow does not wrap words. The lines of the text that fit the designed height of the box are printed.
  A line that is wider than the box is cut with an ellipsis (...). When lines do not fit the box, the last line that is
  printed ends with an ellipsis. Each cut gives a `TextCut` warning.
- A box that grows is divided into lines by its width. It always prints the lines that fit its designed height. It prints
  more lines only while the page has room for them (see below). The box grows downward by the height of the lines beyond
  its designed height. Each cut gives a `TextCut` warning, as above.
- With `VerticalAlign.Middle`, the lines that fit the designed height are centred together in the box, and any further
  lines follow below them. With `Top`, the first line starts at the top edge of the box.
- Blank lines at the end of a text are not a cut. When the lines that are not printed are all blank (empty, white space, or
  only characters that print nothing), nothing that can be seen is lost, so there is no ellipsis and no `TextCut` warning.
  The characters that print nothing are U+00AD, U+061C, U+180E, U+200B to U+200F (the zero width characters and the direction
  marks), U+202A to U+202E, U+2060 to U+2064, U+2066 to U+206F and U+FEFF. Other format characters that are drawn, such as
  the Arabic number signs (U+0600 to U+0605 and U+06DD), are visible. This holds for a box that does
  not grow, for `MaxLines` and for the room of the page alike, whatever the line end is and whatever the direction of the
  text. Blank lines that fit are printed: they take their height in a box that grows and they count when `Middle` centres
  the lines. A line that is lost and has a visible character cuts the text as before, also when blank lines come before or
  after it, and a line that is wider than a box that does not grow is cut with an ellipsis whatever follows it.

An element that grows pushes down the elements under it. The shift of an element is the largest "shift plus growth" of the
elements above it. An element is above another when its bottom edge is at the top edge of the other or higher, or lower than it by no more than
0.05 mm, and it comes first in the order in which the layout is worked out (from the top, with equal positions in template order). Only
the vertical positions are compared: an element that stands beside a growing one, with no overlap sideways, is pushed down as well. An element that
stretches to its section does not push other elements. It may stand over them.

A section grows by the largest "shift plus growth" of its elements. It is printed at its designed height plus that amount.
A growing box prints no more lines than fit in the room that the section may grow into, which is the body of the page less
the designed height of the section (with a tolerance of 0.1 mm). A page header, a page footer and a page number never grow.

## Pages

A report is laid out one page at a time. Each page has a page header at the top, a page footer at the bottom, and the
body between them, where the sections are placed in order. On the first page, the report header is printed above the page
header and makes the body of that page smaller. A section that is not printed is skipped.

**Fit.** A section fits in the room that is left on a page when it is at most 0.1 mm higher than that room.

**Groups stay together.** A chain is the sections that are kept together on one page when they fit on one: the headers of groups that go
inward (each group inside the one before), then one detail row, then the footers that go outward (each group footer outside the one before,
the report footer last). Any of the three parts may be empty. A section that breaks that order starts a new chain of its own: a header of
the same level or of a group outside the one before, a header after a detail row or a footer, a second detail row, a detail row after a
footer, or a footer of the same level or of a group inside the footer before it. So the headers of groups that follow each other, with no
detail row between them, are not kept together: a report whose rows are not printed starts its list on the first page. A header is kept
with the footer that follows it, and a footer with the footers outside it and the report footer, so the report footer is not left alone on
a page. When the rows are printed, the headers go with the first row after them, and the footers with the last row of their group. A
section with `StartOnNewPage` cuts a chain: it begins a new chain of its own, so the sections before it and the sections from it on are not
kept together. A footer that does not fit takes the last detail row with it to the new page, so the footers are not left alone on a page
behind the repeated headers. This holds when the last row and the footers fit on a page together. When they do not, they are placed one by
one (see below), and a footer may then stand alone.

**New pages.** A section with `StartOnNewPage` starts a new page, unless the page is still empty. A page is empty when it holds only the
page header, the page footer and the repeated headers. A chain (see above) that does not fit in the room left goes to a new page when it
fits there in full, with the repeated headers. Otherwise the sections are placed one by one: the sections that fit stay, and a section
that does not fit starts a new page, unless the page is empty.

A section that does not fit on an empty page is printed on it anyway, and a `SectionTooTall` warning is given. The engine
does not move from an empty page to a new one. A report therefore has at most as many pages as it has printed sections,
and at least one page.

**Repeated headers.** When a new page starts, the headers of the groups that the next section is in are printed again at the top of the page, if they
are marked to repeat and were printed before. They are printed starting with the outermost group. If they do not fit together with the next section,
the headers are left out of that page, starting with the outermost, and a `RepeatedHeaderDropped` warning is given.

**Page numbers.** `{page}` and `{pages}` are filled in after the pages are laid out, so `{pages}` is the true number of pages.

**No rows.** A report with no rows prints the report header, the page header, the report footer and the page footer. Its
column values and its sums are empty, and its count is 0.

### A report of orders

The example below prints orders. The rows are grouped by order. The head of an order (a group header of level 1) starts a page and is marked to be
printed again on every page that the order goes on to. Its address is a box that grows with its lines. Each order ends with a foot, the number of its
books and their total, and each page has a header and a footer with its number.

<!-- sample: report-orders -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
fonts.SetFallback("Noto Sans");
var text = new TextStyle { FontFamily = "Noto Sans", Size = 10 };
var bold = text with { Weight = 700 };

var template = new ReportTemplate
{
    PageSize = PageSize.A5,
    MarginLeft = Length.Mm(12),
    MarginTop = Length.Mm(12),
    MarginRight = Length.Mm(12),
    MarginBottom = Length.Mm(12),

    // The rows are grouped by order. Inside an order they are put in order by title.
    Groups = [new ReportSortKey("order")],
    Sorting = [new ReportSortKey("title")],
    Sections =
    [
        // At the top of every page.
        new ReportSection
        {
            Kind = ReportSectionKind.PageHeader,
            Height = Length.Mm(8),
            Elements = [new StaticTextElement { Text = "Harbourside Books", Width = Length.Mm(124), Height = Length.Mm(6), Style = text }],
        },

        // The head of each order (group level 1). It starts a page, and it is printed again on every page that its order goes on to.
        // The address is a box that grows with its lines, and pushes down what is under it.
        new ReportSection
        {
            Kind = ReportSectionKind.GroupHeader,
            GroupLevel = 1,
            Height = Length.Mm(26),
            StartOnNewPage = true,
            RepeatOnEveryPage = true,
            Elements =
            [
                // A grey band behind the head, and a vertical line between its labels and its values; both stretch when the address grows.
                new RectangleElement
                {
                    Width = Length.Mm(124),
                    Height = Length.Mm(23),
                    Fill = Color.FromHex("#F0F0F0"),
                    StretchToSection = true,
                },
                new LineElement
                {
                    X = Length.Mm(20),
                    Orientation = LineOrientation.Vertical,
                    Length = Length.Mm(20),
                    Thickness = Length.Pt(0.5),
                    Color = Color.FromHex("#808080"),
                    StretchToSection = true,
                },
                new StaticTextElement { Text = "Order", Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                new ColumnElement { Column = "order", X = Length.Mm(22), Width = Length.Mm(60), Height = Length.Mm(6), Style = bold },
                new StaticTextElement { Text = "Customer", Y = Length.Mm(7), Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                new ColumnElement
                {
                    Column = "customer",
                    X = Length.Mm(22),
                    Y = Length.Mm(7),
                    Width = Length.Mm(100),
                    Height = Length.Mm(6),
                    Style = text,
                },
                new StaticTextElement { Text = "Ship to", Y = Length.Mm(14), Width = Length.Mm(20), Height = Length.Mm(6), Style = text },
                new ColumnElement
                {
                    Column = "address",
                    X = Length.Mm(22),
                    Y = Length.Mm(14),
                    Width = Length.Mm(100),
                    Height = Length.Mm(6),
                    Style = text,
                    CanGrow = true,
                },
                new LineElement { Y = Length.Mm(24), Length = Length.Mm(124), Thickness = Length.Pt(0.5) },
            ],
        },

        // A line of the list: a book.
        new ReportSection
        {
            Kind = ReportSectionKind.Detail,
            Height = Length.Mm(7),
            Elements =
            [
                new ColumnElement { Column = "title", Width = Length.Mm(80), Height = Length.Mm(6), Style = text },
                new ColumnElement
                {
                    Column = "quantity",
                    X = Length.Mm(82),
                    Width = Length.Mm(14),
                    Height = Length.Mm(6),
                    Style = text,
                    Align = TextAlign.Right,
                },
                new ColumnElement
                {
                    Column = "amount",
                    Format = new ReportFormat { Decimals = 2 },
                    X = Length.Mm(98),
                    Width = Length.Mm(26),
                    Height = Length.Mm(6),
                    Style = text,
                    Align = TextAlign.Right,
                },
            ],
        },

        // The foot of each order: how many books, and the total.
        new ReportSection
        {
            Kind = ReportSectionKind.GroupFooter,
            GroupLevel = 1,
            Height = Length.Mm(8),
            Elements =
            [
                new StaticTextElement { Text = "Books", Width = Length.Mm(20), Height = Length.Mm(6), Style = bold },
                new AggregateElement
                {
                    Function = AggregateFunction.Count,
                    X = Length.Mm(22),
                    Width = Length.Mm(20),
                    Height = Length.Mm(6),
                    Style = bold,
                },
                new AggregateElement
                {
                    Function = AggregateFunction.Sum,
                    Column = "amount",
                    Format = new ReportFormat { Decimals = 2 },
                    X = Length.Mm(98),
                    Width = Length.Mm(26),
                    Height = Length.Mm(6),
                    Style = bold,
                    Align = TextAlign.Right,
                },
            ],
        },

        // At the bottom of every page: its number, and the number of pages of the report.
        new ReportSection
        {
            Kind = ReportSectionKind.PageFooter,
            Height = Length.Mm(8),
            Elements =
            [
                new PageNumberElement
                {
                    Pattern = "Page {page} of {pages}",
                    Width = Length.Mm(124),
                    Height = Length.Mm(6),
                    Style = text,
                    Align = TextAlign.Right,
                },
            ],
        },
    ],
};

// Two orders: a long one, whose list goes over two pages, and a short one. The rows may come in any order.
var rows = new List<IReadOnlyList<object?>>();
for (var book = 30; book >= 1; book--)
{
    rows.Add([
        "ORD-1001", "Willow Lane Reading Club",
        "14 Quill Street\nInkwell Cross\nNorthfold", $"Book {book:00}", 1 + (book % 3), 9.5m + book]);
}

rows.Add(["ORD-1002", "Tern Island Library", "2 Gull Walk\nTern Island", "Salt and Cedar", 2, 14.20m]);
rows.Add(["ORD-1002", "Tern Island Library", "2 Gull Walk\nTern Island", "Lanterns of the Lower Town", 5, 10.00m]);
var data = new ReportData(["order", "customer", "address", "title", "quantity", "amount"], rows);

var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
using (var pdf = File.Create(Path.Combine(outputFolder, "orders.pdf")))
{
    result.Document.SavePdf(pdf);
}

Console.WriteLine($"{result.Document.Pages.Count} pages");
```

The first order has 30 books, which take two pages, and the second has a page of its own, so the report has three pages. The head of the first order,
with the whole of its address, is at the top of both of its pages; its foot is after its last book and nowhere else. `{pages}` is the number of pages
of the whole report, so the last footer says `Page 3 of 3`.

### Example: an order form and its list

The example below has an order form for each order, followed by the list of the books on the order. A detail row is a
book. Each level of the groups has a column of its own (a column may be a key only once): level 1 groups by `OrderNo`, level 2 by
`ListNo` (one value for all the rows of an order, so each order has one list), and level 3 by `Shelf`.

- The order form is a group header at group level 1 (a new `OrderNo`). It takes the whole body of its page.
- The list of books is a group header at group level 2 (a new `ListNo`), with `StartOnNewPage` and `RepeatOnEveryPage`. It starts on a new
  page, and its header is printed again on every page that the list goes on to.
- The shelf is a group header at group level 3 (a new `Shelf`).

With two orders, A with a long list and B with a short one, the document has five pages:

| Page | Content |
| --- | --- |
| 1 | The order form of order A |
| 2 | The list of books of order A: the list header and the rows |
| 3 | The list header of order A, printed again, the rest of the rows, and the footers |
| 4 | The order form of order B |
| 5 | The list of books of order B: the list header and the rows |

The order form takes a page of its own, so the list starts on a new page. Page 3 repeats the list header, because the list
goes on to a new page.

## Images

An `ImageElement` is a box with a designed `Width` and `Height`. A PNG, JPEG or WebP picture, or an SVG drawing, is drawn in it, by default at
the largest size that keeps its proportions and that the box allows. Where the image stands in the box when the box has room over
is given by `Align`. The default is the middle.

- `Fit` is `ImageFit.Contain` by default, which keeps the proportions and shows all of the image. `ImageFit.Cover` keeps the proportions and fills
  the box, and what reaches beyond it is cut off (`Align` says which part is kept). `ImageFit.Stretch` gives the image the size of the box.
- `Opacity` fades the image, from 0 (it is not seen) to 1 (the default). A value outside that range is an error of the template.
- `Key` names an image that is the same in every row. `Column` names a column whose value is the key of the image. Give
  exactly one of them.
- `ReportOptions.Images` gives the image for a key, or null when there is none. A key is asked for once in a report, and
  the picture is written to the file once.
- An empty value draws nothing and gives no warning. A key that has no image draws nothing and gives a `MissingImage` warning.
- `Grayscale` draws the picture in grey tones. Its transparency is kept.
- A picture that is cut, or has a damaged header, or that is not a PNG, a JPEG or a WebP, is refused when it is loaded with `DocumentImage.Load`, which throws
  a `HattatImageException`. So is a PNG with a block of its pixels or of its palette that fails its check sum (a block of another kind, a comment for
  example, is not checked). A JPEG has no check sum, so damage to its coded data that leaves the file whole is not found; the picture is then wrong
  where the damage is.
- An SVG drawing is loaded with `DocumentImage.LoadSvg` and is given by `ReportOptions.Images` as a picture is, a logo in a page header for
  example. It is drawn as vector paths. What is not supported in it is left out or drawn in a simpler way: the report gives an
  `ImagePartNotDrawn` warning for the element (it has parts that are not drawn, or not as the file says), and `Document.Warnings` says which
  feature it is. A line that only the box stretches unevenly (`ImageFit.Stretch`) is drawn with one width, and that is told only by
  `Document.Warnings`: the report has no warning for it. A drawing whose lines would have too many dashes in the box of an element, or that is
  too much work to draw in it, stops the report with a `HattatImageException` (see [SVG drawings](images.md#svg-drawings)).

<!-- sample: report-pictures -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");
var style = new TextStyle { FontFamily = "Noto Sans", Size = 11 };

// A picture is a PNG or a JPEG file that DocumentImage.Load reads and checks. An application loads its own files; here the library makes
// two small ones, so that the example needs no file.
DocumentImage Cover(string colour)
{
    var cover = new Document(new DocumentOptions { Fonts = fonts });
    var page = cover.AddPage(new PageSize(Length.Mm(20), Length.Mm(30)), Length.Zero);
    page.AddRectangle(new Rectangle { Width = Length.Mm(20), Height = Length.Mm(30), Fill = Color.FromHex(colour) });
    using var png = new MemoryStream(cover.RenderPage(0, 96));
    return DocumentImage.Load(png);
}

// The pictures by key. The report asks for a key once, however many rows have it, and writes its picture to the file once.
var pictures = new Dictionary<string, DocumentImage>(StringComparer.Ordinal)
{
    ["logo"] = Cover("#B03A2E"),
    ["cover-1"] = Cover("#2E6DB0"),
    ["cover-2"] = Cover("#3AB02E"),
};

var template = new ReportTemplate
{
    PageSize = PageSize.A5,
    MarginLeft = Length.Mm(15),
    MarginTop = Length.Mm(15),
    MarginRight = Length.Mm(15),
    MarginBottom = Length.Mm(15),
    Sections =
    [
        // A picture with a key of its own is the same in every report (a logo). Grayscale draws it in grey tones.
        new ReportSection
        {
            Kind = ReportSectionKind.ReportHeader,
            Height = Length.Mm(22),
            Elements = [new ImageElement
            {
                Key = "logo",
                Width = Length.Mm(20),
                Height = Length.Mm(20),
                Align = ImageAlign.Left,
                Grayscale = true,
            }],
        },

        // A picture whose key is the value of a column changes from row to row. It is drawn as large as its box allows, and
        // Align says where it stands when the box has room over.
        new ReportSection
        {
            Kind = ReportSectionKind.Detail,
            Height = Length.Mm(28),
            Elements =
            [
                new ImageElement
                {
                    Column = "cover",
                    Y = Length.Mm(1),
                    Width = Length.Mm(20),
                    Height = Length.Mm(26),
                    Align = ImageAlign.Left,
                },
                new ColumnElement
                {
                    Column = "title",
                    X = Length.Mm(24),
                    Y = Length.Mm(2),
                    Width = Length.Mm(81),
                    Height = Length.Mm(6),
                    Style = style,
                },
            ],
        },
    ],
};

var data = new ReportData(
    ["title", "cover"],
    [
        ["Atlas of Quiet Harbours", "cover-1"],
        ["Bread and Binding", "cover-2"],
        ["Clockwork Orchard", "cover-1"],
        ["Dune Light", "cover-9"],
        ["Ember Letters", null],
    ]);

// An empty value draws nothing and says nothing. A key that the function has no picture for draws nothing, and is a warning.
var result = Report.Render(template, data, new ReportOptions { Fonts = fonts, Images = key => pictures.GetValueOrDefault(key) });
foreach (var warning in result.Warnings)
{
    Console.WriteLine($"{warning.Kind} at {warning.Path}: {warning.Message}");
}

using (var pdf = File.Create(Path.Combine(outputFolder, "covers.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

In the example the logo is drawn in grey tones, and each book has the cover that its key gives. The first and the third book have the same cover,
which is in the file once. The key of the fourth book has no picture, which is a `MissingImage` warning, and the fifth book has no key, which draws
nothing and says nothing.

## Document information

`ReportOptions.Title`, `Author`, `Subject`, `Keywords`, `Creator` and `Created` are what a PDF viewer shows about the file. They are given to
the document of the report as they are, and they are the fields of `DocumentOptions` of the same names (see
[output.md](output.md#document-information)): a field that is null is not written, and the report never reads the clock, so the same input
gives the same file.

<!-- sample: report-information -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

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
            Elements =
            [
                new ColumnElement
                {
                    Column = "title",
                    Width = Length.Mm(80),
                    Height = Length.Mm(6),
                    Style = new TextStyle { FontFamily = "Noto Sans" },
                },
            ],
        },
    ],
};
var data = new ReportData(["title"], [["Atlas of Quiet Harbours"]]);

// What a PDF viewer shows about the file. A field that is not given is not written, and the clock is never read.
var options = new ReportOptions
{
    Fonts = fonts,
    Title = "Order 481",
    Author = "The Quiet Shelf Bookshop",
    Subject = "Books ordered by A. Reader",
    Keywords = "books, order 481",
    Creator = "Order desk",
    Created = new DateTimeOffset(2026, 3, 4, 9, 30, 0, TimeSpan.FromHours(3)),
};

var result = Report.Render(template, data, options);
using (var pdf = File.Create(Path.Combine(outputFolder, "information.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

## Warnings and errors

`ReportResult.Warnings` says what the report has to say about its data and its template. What the fonts need, and which features of the SVG
drawings are not drawn, is said by `Document.Warnings`. A warning is given once for each kind of warning and element, with the number of times it happened.
The exceptions are `MissingColumn` and `MissingParameter`: each is given once for each name, however many elements use that name, and its
place is the first one that met it. A warning never contains a value of a row. A warning does not stop the report.

| Warning | Meaning |
| --- | --- |
| `MissingColumn` | A column that the template uses (in an element, `Groups` or `Sorting`) is not in the data. Its value is empty in every row. |
| `MissingParameter` | A parameter that the template uses is not given. Its value is empty. |
| `NotANumber` | A value that is summed is not a finite number. It is left out of the sum. |
| `MissingImage` | The images have no image for a key. Nothing is drawn. |
| `ImagePartNotDrawn` | An image has parts that are not drawn, or not as the file says (an SVG drawing). `Document.Warnings` says which. |
| `TextCut` | A text is cut with an ellipsis, because it is wider than its box or has more lines than can be printed. Blank lines are not a cut. |
| `SectionTooTall` | A section is taller than the body of a page. It is printed on an empty page anyway, and may go beyond the body. |
| `RepeatedHeaderDropped` | A repeated header is left off a page, because it does not fit there. |

The example reads the warnings of a report whose template asks for more than the data and the options have:

<!-- sample: report-warnings -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");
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
            Elements =
            [
                // A box that does not grow, and a title that is wider than it is.
                new ColumnElement { Column = "title", Width = Length.Mm(30), Height = Length.Mm(6), Style = style },

                // A column that the data does not have, and a parameter that nobody gave.
                new ColumnElement { Column = "rating", X = Length.Mm(35), Width = Length.Mm(20), Height = Length.Mm(6), Style = style },
                new ParameterElement { Name = "shelf", X = Length.Mm(60), Width = Length.Mm(20), Height = Length.Mm(6), Style = style },
            ],
        },
    ],
};

var data = new ReportData(["title"], [["Atlas of Quiet Harbours"], ["Bread and Binding"]]);

// A warning does not stop the report: the engine prints what it can, and says what it could not do.
// A warning never has a value of a row in it.
var result = Report.Render(template, data, new ReportOptions { Fonts = fonts });
foreach (var warning in result.Warnings)
{
    Console.WriteLine($"{warning.Kind} at {warning.Path} ({warning.Count}): {warning.Message}");
}

// What the fonts and the drawings have to say (a character that no font has, for example) is in the warnings of the document.
foreach (var warning in result.Document.Warnings)
{
    Console.WriteLine($"{warning.Kind}: {warning.Message}");
}

using (var pdf = File.Create(Path.Combine(outputFolder, "warnings.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

The example gives three warnings: `MissingColumn` for the column `rating` and `MissingParameter` for the parameter `shelf`, each once for its name,
and `TextCut` for the title that is wider than its box, which is cut in both rows.

The errors that stop a report are these:

- `ReportTemplateException`: the template is not right. Its `Errors` holds every error, with its path (see the example below).
- `ReportDataException`: a row has a different number of values than the data has columns, or a value cannot be worked with (a sum that does
  not fit in decimal, for example). `RowIndex` is the number of the row, counted from 0 in the order in which the data gives the rows, and it
  is null when the error is not about one row. `Column` is the name of the column, and it is null when there is none. The message never
  gives a value.
- `ArgumentException` (and the exceptions derived from it, such as `ArgumentNullException`): an argument or an option is missing or is not
  right. So is a text of the information of the document (`ReportOptions.Title` and the fields like it) that has a surrogate that has no pair.
- `OperationCanceledException`: the `CancellationToken` that `Report.Render` was given was cancelled. It is looked at between rows and between
  pages.
- `HattatImageException`: the lines of an SVG drawing would have too many dashes in the box of an image element, or the drawing is too much
  work to draw in it: too many shapes lie over each other, or too many of their edges cross the same rows (see
  [SVG drawings](images.md#svg-drawings)). The message begins with the path of the element.
- `HattatFontException`: a character of a text has no glyph in any font, and `ReportOptions.MissingGlyphs` is `ThrowException`. The
  exception names the character. With the default (`WarnAndUsePlaceholder`), the placeholder is drawn and a warning is put in
  `Document.Warnings`; `UsePlaceholderSilently` draws it and says nothing.
- Any exception that the application's own code throws: `ReportOptions.Images`, `ReportOptions.Formatter` and `ReportOptions.TextComparer`
  are called by the thread that calls `Report.Render`, one call at a time, and an exception that one of them throws comes out of `Render` as
  it is, not wrapped.

The template of the next example has two errors. They are found before any row is read, and they come in one exception:

<!-- sample: report-template-errors -->
```csharp
using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.SetFallback("Noto Sans");

ReportTemplate Make(string family, Length y) => new()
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
            Elements =
            [
                new ColumnElement
                {
                    Column = "title",
                    Y = y,
                    Width = Length.Mm(80),
                    Height = Length.Mm(6),
                    Style = new TextStyle { FontFamily = family },
                },
            ],
        },
    ],
};

var data = new ReportData(["title"], [["Atlas of Quiet Harbours"]]);
var options = new ReportOptions { Fonts = fonts };

// A template that is not right is refused before a row is read, and the exception has every error at once, each with its path.
try
{
    Report.Render(Make("Garamond", Length.Mm(10)), data, options);
}
catch (ReportTemplateException error)
{
    foreach (var problem in error.Errors)
    {
        Console.WriteLine($"{problem.Path}: {problem.Message}");
    }
}

// With the errors put right, the same call makes the report.
var result = Report.Render(Make("Noto Sans", Length.Zero), data, options);
using (var pdf = File.Create(Path.Combine(outputFolder, "fixed.pdf")))
{
    result.Document.SavePdf(pdf);
}
```

The two errors of the template above are in one exception: the font family `Garamond` is not registered in the fonts, and the element, which is placed
10 mm down in a section 7 mm high, is not inside its section. Each error has the path `Sections[0].Elements[0]`.

## Not in this version

- Striped rows (a different colour for every other row).
- A note that marks a document as cut.
- A template that is read from a JSON file. A template is a C# object.
- A link element in a template. A link is added after `Report.Render`, with `Page.AddLink` on a page of `ReportResult.Document.Pages`.
- Averages, minimums and maximums. Only `Sum` and `Count` are available.
- QR codes and bar codes.
- Several copies of a report in one file, and page numbers that restart for each document in a file. `{page}` counts the
  pages of the report.
- Conditional printing. A section is printed or not with its `Print` property.
- More than one style in a text box. See the known limits in [text layout](text-layout.md).
