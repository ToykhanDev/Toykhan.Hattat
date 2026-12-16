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

The shop, the names and the figures in the examples are invented.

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
| `ImageElement` | A PNG or JPEG picture (see [Images](#images)). |

A text element is a box with a designed `Width` and `Height`, both above 0. It has a `Style`, and its lines are set by
`Align`, `Direction`, `VerticalAlign` (`Top` by default, or `Middle`), `Background`, `CanGrow` and `MaxLines`. A page header,
a page footer and a page number cannot grow.

- `MaxLines` is the most lines that the box prints, 1 or more (null is no limit). No box prints more lines than it says, whether it
  grows or not.
- A box that does not grow still prints at least one line, even when the first line is higher than the designed height of the box.
- `Background` is the colour that the box is filled with before its text. When the box has grown, the fill covers the grown box, not only
  the designed height. The default is transparent.

A vertical line or a rectangle with `StretchToSection` keeps its top edge, moved down by the shift of the elements above it, and its
bottom edge moves down by the amount that the section grows. So the bottom edge keeps the distance from the bottom of the section that
it was designed with. It does not push other elements, and it may stand over them. A horizontal line cannot do this.

## Data

`ReportData` holds the names of the columns and the rows. Each row has a value for each column, in the order of the
columns. A value that is null or `DBNull` is empty.

- A column is found by its name. The name is compared exactly: the case of the letters counts, and no culture is read.
  Two columns may not have the same name, and a name may not be empty.
- The rows are read once, by `Report.Render`, after the template has been checked. If a row has a different number of values than the data has
  columns, the report stops with a `ReportDataException`. That exception gives the number of the row and the name of
  the column. It never gives a value.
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

The separators come from `ReportOptions.Culture`. When it is null, the invariant culture is used. The culture of the
thread is never read, so the same report is the same on every machine.

`ReportOptions.Formatter` may write a column, a parameter or an aggregate itself. The formatter is asked first. When it
returns null, the engine writes the value with its format.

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

An element that grows pushes down the elements under it. The shift of an element is the largest "shift plus growth" of the
elements above it. An element is above another when its bottom edge passes the top edge of the other by at most 0.05 mm,
and it comes first in the order in which the layout is worked out (from the top, with equal positions in template order).
Sideways overlap is not checked. An element that stretches to its section does not push other elements. It may stand over them.

A section grows by the largest "shift plus growth" of its elements. It is printed at its designed height plus that amount.
A growing box prints no more lines than fit in the room that the section may grow into, which is the body of the page less
the designed height of the section (with a tolerance of 0.1 mm). A page header, a page footer and a page number never grow.

## Pages

A report is laid out one page at a time. Each page has a page header at the top, a page footer at the bottom, and the
body between them, where the sections are placed in order. On the first page, the report header is printed above the page
header and makes the body of that page smaller. A section that is not printed is skipped.

**Fit.** A section fits in the room that is left on a page when it is at most 0.1 mm higher than that room.

**Groups stay together.** A chain is a run of group headers that follow each other, together with the first section after them. The
sections of a chain are kept together on one page when they fit on one. A section with `StartOnNewPage` cuts the chain: it begins a new
chain of its own, so the sections before it and the sections from it on are not kept together. A last detail row keeps the group footers
and the report footer that follow it in the same way. A footer that does not fit takes the last detail row with it to the new page, so
the footers are not left alone on a page behind the repeated headers. This holds when the last row and the footers fit on a page together.
When they do not, they are placed one by one (see below), and a footer may then stand alone. A report with no detail section has no row to
take along, so a footer may stand alone there too.

**New pages.** A section with `StartOnNewPage` starts a new page, unless the page is still empty. A page is empty when it
holds only the page header, the page footer and the repeated headers. A chain of sections (see above) that does not fit in the room
left goes to a new page when it fits there in full, with the repeated headers. Otherwise the sections are placed one by
one: the sections that fit stay, and a section that does not fit starts a new page, unless the page is empty.

A section that does not fit on an empty page is printed on it anyway, and a `SectionTooTall` warning is given. The engine
does not move from an empty page to a new one. A report therefore has at most as many pages as it has printed sections,
and at least one page.

**Repeated headers.** When a new page starts, the headers of the groups that the next section is in are printed again at the
top of the page, if they are marked to repeat and were printed before. They are printed starting with the outermost group. If they do not fit together with the next
section, the headers are left out of that page, starting with the outermost, and a `RepeatedHeaderDropped` warning is
given.

**Page numbers.** `{page}` and `{pages}` are filled in after the pages are laid out, so `{pages}` is the true number of pages.

**No rows.** A report with no rows prints the report header, the page header, the report footer and the page footer. Its
column values and its sums are empty, and its count is 0.

### Example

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

An `ImageElement` is a box with a designed `Width` and `Height`. A PNG or a JPEG picture is drawn in it, at the largest
size that keeps its proportions and that the box allows. Where the picture stands in the box when the box has room over
is given by `Align`. The default is the middle.

- `Key` names an image that is the same in every row. `Column` names a column whose value is the key of the image. Give
  exactly one of them.
- `ReportOptions.Images` gives the image for a key, or null when there is none. A key is asked for once in a report, and
  the picture is written to the file once.
- An empty value draws nothing and gives no warning. A key that has no image draws nothing and gives a `MissingImage` warning.
- `Grayscale` draws the picture in grey tones. Its transparency is kept.
- A picture that is cut, or has a damaged header, or that is not a PNG or a JPEG, is refused when it is loaded with
  `DocumentImage.Load`, which throws a `HattatImageException`. So is a PNG with a block that fails its check sum. A JPEG has no check sum, so
  damage to its coded data that leaves the file whole is not found; the picture is then wrong where the damage is.

## Warnings and errors

`ReportResult.Warnings` says what the report has to say about its data and its template. What the fonts need is said by
`Document.Warnings`. A warning is given once for each kind of warning and element, with the number of times it happened.
The exceptions are `MissingColumn` and `MissingParameter`: each is given once for each name, however many elements use that name, and its
place is the first one that met it. A warning never contains a value of a row. A warning does not stop the report.

| Warning | Meaning |
| --- | --- |
| `MissingColumn` | A column that the template uses (in an element, `Groups` or `Sorting`) is not in the data. Its value is empty in every row. |
| `MissingParameter` | A parameter that the template uses is not given. Its value is empty. |
| `NotANumber` | A value that is summed is not a finite number. It is left out of the sum. |
| `MissingImage` | The images have no image for a key. Nothing is drawn. |
| `TextCut` | A text is cut with an ellipsis, because it is wider than its box or has more lines than can be printed. |
| `SectionTooTall` | A section is taller than the body of a page. It is printed on an empty page anyway, and may go beyond the body. |
| `RepeatedHeaderDropped` | A repeated header is left off a page, because it does not fit there. |

The errors that stop a report are these:

- `ReportTemplateException`: the template is not right. Its `Errors` holds every error, with its path.
- `ReportDataException`: a row has a different number of values than the data has columns, or a value cannot be worked with (a sum that does
  not fit in decimal, for example). `RowIndex` is the number of the row, counted from 0 in the order in which the data gives the rows, and it
  is null when the error is not about one row. `Column` is the name of the column, and it is null when there is none. The message never
  gives a value.
- `ArgumentException` (and the exceptions derived from it, such as `ArgumentNullException`): an argument or an option is missing or is not
  right.
- `OperationCanceledException`: the `CancellationToken` that `Report.Render` was given was cancelled. It is looked at between rows and between
  pages.
- `HattatFontException`: a character of a text has no glyph in any font, and `ReportOptions.MissingGlyphs` is `ThrowException`. The
  exception names the character. With the default (`WarnAndUsePlaceholder`), the placeholder is drawn and a warning is put in
  `Document.Warnings`; `UsePlaceholderSilently` draws it and says nothing.
- Any exception that the application's own code throws: `ReportOptions.Images`, `ReportOptions.Formatter` and `ReportOptions.TextComparer`
  are called by the thread that calls `Report.Render`, one call at a time, and an exception that one of them throws comes out of `Render` as
  it is, not wrapped.

## Not in this version

- Zebra and striped rows.
- A note that marks a document as cut.
- A template that is read from a JSON file. A template is a C# object.
- Averages, minimums and maximums. Only `Sum` and `Count` are available.
- SVG, WebP, QR codes and bar codes. Only PNG and JPEG pictures are available.
- Dashed lines and underlined text.
- Several copies of a report in one file, and page numbers that restart for each document in a file. `{page}` counts the
  pages of the report.
- Conditional printing. A section is printed or not with its `Print` property.
- More than one style in a text box. See the known limits in [text layout](text-layout.md).
