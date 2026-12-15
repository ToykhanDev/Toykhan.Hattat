using Toykhan.Hattat;

// A small document with text in three scripts. The texts are invented. The fonts are those that the tests of the library use; an application
// supplies its own. The files are written to the "out" folder at the root of the repository.
var root = FindRepositoryRoot();
var fontFolder = Path.Combine(root, "tests", "Toykhan.Hattat.Tests", "assets", "fonts");
var outputFolder = Path.Combine(root, "out");
Directory.CreateDirectory(outputFolder);

using var fonts = new FontCollection();
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Regular.ttf"));
fonts.AddFile(Path.Combine(fontFolder, "NotoSans-Bold.ttf"));
fonts.AddFile(Path.Combine(fontFolder, "NotoSansArabic-Regular.ttf"));
fonts.SetFallback("Noto Sans", "Noto Sans Arabic");

var document = new Document(new DocumentOptions { Fonts = fonts });
var page = document.AddPage(PageSize.A4, Length.Mm(20));

var title = page.AddText(new TextBox
{
    Width = page.ContentWidth,
    Text = "Hello, Hattat",
    Style = new TextStyle { FontFamily = "Noto Sans", Size = 24, Weight = 700 },
});
var ruleY = title.Height + Length.Mm(2);
page.AddLine(Length.Zero, ruleY, page.ContentWidth, ruleY, Length.Mm(0.5), Color.FromHex("#1F3A5F"));

page.AddText(new TextBox
{
    Y = ruleY + Length.Mm(4),
    Width = page.ContentWidth,
    Text = "Text in one box may hold several scripts: English, Turkish (İstanbul, ışık) and Arabic (مكتبة الخطاط).",
    Style = new TextStyle { FontFamily = "Noto Sans", Size = 12 },
});

foreach (var warning in document.Warnings)
{
    Console.WriteLine($"{warning.Kind}: {warning.Message}");
}

var pdfPath = Path.Combine(outputFolder, "hello.pdf");
using (var pdf = File.Create(pdfPath))
{
    document.SavePdf(pdf);
}

var pngPath = Path.Combine(outputFolder, "hello.png");
File.WriteAllBytes(pngPath, document.RenderPage(0, 144));

Console.WriteLine($"Wrote {pdfPath} and {pngPath}");
return 0;

static string FindRepositoryRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Toykhan.Hattat.slnx")))
    {
        directory = directory.Parent;
    }

    return directory?.FullName ?? throw new InvalidOperationException("The folder of Toykhan.Hattat.slnx was not found above the program.");
}
