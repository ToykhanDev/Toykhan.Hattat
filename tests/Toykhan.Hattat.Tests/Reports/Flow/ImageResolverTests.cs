using Toykhan.Hattat.Reports;
using Toykhan.Hattat.Tests.Reports.Support;
using Toykhan.Hattat.Tests.Support;
using Xunit;

namespace Toykhan.Hattat.Tests.Reports.Flow;

public class ImageResolverTests
{
    private const string Path = "Sections[3].Elements[2]";
    private const string OtherPath = "Sections[5].Elements[0]";

    private static readonly ImageElement ByKey = new() { Width = Length.Mm(40), Height = Length.Mm(58), Key = "cover-01" };
    private static readonly ImageElement ByColumn = new() { Width = Length.Mm(40), Height = Length.Mm(58), Column = "cover" };

    // An application that has the images that it is given and counts what it is asked.
    private sealed class Shelf
    {
        private readonly Dictionary<string, DocumentImage> _images;

        internal Shelf(params string[] keys) => _images = keys.ToDictionary(key => key, _ => ImageStubs.New(), StringComparer.Ordinal);

        internal List<string> Asked { get; } = [];

        internal DocumentImage Image(string key) => _images[key];

        internal DocumentImage? Find(string key)
        {
            Asked.Add(key);
            return _images.GetValueOrDefault(key);
        }
    }

    [Fact]
    public void A_key_is_asked_for_once()
    {
        var shelf = new Shelf("cover-01", "cover-02");
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(shelf.Find, warnings);

        var first = resolver.Find("cover-01", ByKey, Path);
        var again = resolver.Find("cover-01", ByKey, Path);
        var elsewhere = resolver.Find("cover-01", ByColumn, OtherPath);
        var other = resolver.Find("cover-02", ByColumn, OtherPath);

        OrdinalAssert.Equal(["cover-01", "cover-02"], shelf.Asked);
        Assert.Same(shelf.Image("cover-01"), first);
        Assert.Same(first, again);
        Assert.Same(first, elsewhere);
        Assert.Same(shelf.Image("cover-02"), other);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void An_image_that_is_not_found_is_remembered_too_and_is_a_warning_every_time_that_it_is_printed()
    {
        var shelf = new Shelf();
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(shelf.Find, warnings);

        Assert.Null(resolver.Find("cover-09", ByKey, Path));
        Assert.Null(resolver.Find("cover-09", ByKey, Path));
        Assert.Null(resolver.Find("cover-09", ByKey, OtherPath));

        OrdinalAssert.Equal(["cover-09"], shelf.Asked);
        var list = warnings.ToList();
        Assert.Equal(2, list.Count);
        Assert.All(list, warning => Assert.Equal(ReportWarningKind.MissingImage, warning.Kind));
        OrdinalAssert.Equal([Path, OtherPath], list.Select(warning => warning.Path));
        Assert.Equal([2, 1], list.Select(warning => warning.Count));
    }

    [Fact]
    public void An_image_of_the_page_header_that_is_not_found_is_a_warning_on_every_page_and_is_asked_for_once()
    {
        var shelf = new Shelf();
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(shelf.Find, warnings);

        // The element of the page header is asked for on each of the five pages, and an element of a block on one.
        for (var page = 0; page < 5; page++)
        {
            Assert.Null(resolver.Find("logo", ByKey, Path));
        }

        Assert.Null(resolver.Find("logo", ByKey, OtherPath));

        OrdinalAssert.Equal(["logo"], shelf.Asked);
        Assert.Equal([5, 1], warnings.ToList().Select(warning => warning.Count));
    }

    [Fact]
    public void Keys_that_differ_in_case_or_in_a_space_are_different_keys()
    {
        var shelf = new Shelf("cover-01", "Cover-01", "cover-01 ");
        var resolver = new ImageResolver(shelf.Find, new WarningCollector());

        var a = resolver.Find("cover-01", ByKey, Path);
        var b = resolver.Find("Cover-01", ByKey, Path);
        var c = resolver.Find("cover-01 ", ByKey, Path);

        Assert.Equal(3, shelf.Asked.Count);
        Assert.NotSame(a, b);
        Assert.NotSame(a, c);
        Assert.NotSame(b, c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void A_key_that_is_null_or_empty_is_not_asked_for_and_is_no_warning(string? key)
    {
        var shelf = new Shelf();
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(shelf.Find, warnings);

        Assert.Null(resolver.Find(key, ByColumn, Path));
        Assert.Null(resolver.Find(key, ByKey, Path));

        Assert.Empty(shelf.Asked);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void A_key_that_is_only_a_space_is_a_key()
    {
        var shelf = new Shelf();
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(shelf.Find, warnings);

        Assert.Null(resolver.Find(" ", ByColumn, Path));

        OrdinalAssert.Equal([" "], shelf.Asked);
        Assert.Single(warnings.ToList());
    }

    [Fact]
    public void Without_a_function_every_key_is_not_found()
    {
        var warnings = new WarningCollector();
        var resolver = new ImageResolver(null, warnings);

        Assert.Null(resolver.Find("cover-01", ByKey, Path));
        Assert.Null(resolver.Find("cover-01", ByKey, Path));
        Assert.Null(resolver.Find(null, ByKey, Path));
        Assert.Null(resolver.Find(string.Empty, ByColumn, Path));

        var warning = Assert.Single(warnings.ToList());
        Assert.Equal(ReportWarningKind.MissingImage, warning.Kind);
        Assert.Equal(2, warning.Count);
    }

    [Fact]
    public void The_warning_of_a_key_that_belongs_to_the_element_names_the_key()
    {
        var resolver = new ImageResolver(new Shelf().Find, warnings: Collect(out var warnings));

        resolver.Find("cover-01", ByKey, Path);

        var warning = Assert.Single(warnings.ToList());
        OrdinalAssert.Equal([Path, "cover-01"], [warning.Path, warning.Name]);
        Assert.Equal("No image was found for \"cover-01\"; nothing is drawn.", warning.Message);
    }

    [Fact]
    public void The_warning_of_a_key_that_comes_from_a_column_names_the_column_and_never_the_value_of_the_row()
    {
        var resolver = new ImageResolver(new Shelf().Find, Collect(out var warnings));

        resolver.Find("secret-cover-77", ByColumn, Path);
        resolver.Find("secret-cover-78", ByColumn, Path);

        var warning = Assert.Single(warnings.ToList());
        OrdinalAssert.Equal([Path, "cover"], [warning.Path, warning.Name]);
        Assert.Equal(2, warning.Count);
        Assert.DoesNotContain("secret", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("77", warning.Message, StringComparison.Ordinal);
        Assert.Equal("No image was found for a key of the column \"cover\"; nothing is drawn.", warning.Message);
    }

    [Fact]
    public void An_element_that_has_neither_a_key_nor_a_column_has_no_name_to_give()
    {
        var resolver = new ImageResolver(new Shelf().Find, Collect(out var warnings));
        var bare = new ImageElement { Width = Length.Mm(10), Height = Length.Mm(10) };

        resolver.Find("cover-01", bare, Path);

        Assert.Null(Assert.Single(warnings.ToList()).Name);
    }

    [Fact]
    public void What_the_function_throws_comes_out_as_it_is_and_nothing_is_kept_for_the_key()
    {
        var calls = 0;
        var image = ImageStubs.New();
        var resolver = new ImageResolver(
            key =>
            {
                calls++;
                return calls == 1 ? throw new InvalidOperationException("the shelf is closed") : image;
            },
            Collect(out var warnings));

        var thrown = Assert.Throws<InvalidOperationException>(() => resolver.Find("cover-01", ByKey, Path));

        OrdinalAssert.Equal(["the shelf is closed"], [thrown.Message]);
        Assert.Same(image, resolver.Find("cover-01", ByKey, Path));
        Assert.Equal(2, calls);
        Assert.Empty(warnings.ToList());
    }

    [Fact]
    public void A_resolver_has_to_have_a_collector()
    {
        Assert.Throws<ArgumentNullException>("warnings", () => new ImageResolver(null, null!));
    }

    [Fact]
    public void An_element_has_to_be_given_when_a_key_is_asked_for_and_a_path_too()
    {
        var resolver = new ImageResolver(null, new WarningCollector());

        Assert.Throws<ArgumentNullException>("element", () => resolver.Find("cover-01", null!, Path));
        Assert.Throws<ArgumentNullException>("path", () => resolver.Find("cover-01", ByKey, null!));
    }

    private static WarningCollector Collect(out WarningCollector collector) => collector = new WarningCollector();
}
