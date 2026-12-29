using HelloHattat;

// The invoice of a bookshop that does not exist (Invoice.cs): a drawing as the logo, underlined text, dashed lines, a link, the information of the
// document and text in three languages. The files are written to the "out" folder at the root of the repository.
var root = FindRepositoryRoot();
var sample = Path.Combine(root, "samples", "HelloHattat");
var outputFolder = Path.Combine(root, "out");
Directory.CreateDirectory(outputFolder);

using var fonts = Invoice.Fonts(Path.Combine(root, "tests", "Toykhan.Hattat.Tests", "assets", "fonts"));
var document = Invoice.Build(fonts, Path.Combine(sample, "logo.svg"));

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
