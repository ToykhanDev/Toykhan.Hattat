using Toykhan.Hattat.Unicode;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// UcdFiles finds the files that tools/unicode/fetch.sh downloads, and a file that is not there is an error with the
/// command that fetches it: the conformance tests that depend on the files can never pass, or be skipped, without them.
/// </summary>
public class UcdFilesTests
{
    [Theory]
    [InlineData("BidiTest.txt")]
    [InlineData("BidiCharacterTest.txt")]
    [InlineData("LineBreakTest.txt")]
    [InlineData("BidiBrackets.txt")]
    public void Path_is_the_file_below_artifacts_ucd_in_the_repository(string name)
    {
        var path = UcdFiles.Path(name);

        Assert.True(File.Exists(path));
        Assert.Equal(name, Path.GetFileName(path));

        // artifacts/ucd/<Unicode version>/<name>, below the folder that holds the solution file.
        var versionFolder = Path.GetDirectoryName(path)!;
        Assert.Equal(UnicodeProperties.UnicodeVersion, Path.GetFileName(versionFolder));
        var ucdFolder = Path.GetDirectoryName(versionFolder)!;
        Assert.Equal("ucd", Path.GetFileName(ucdFolder));
        var artifactsFolder = Path.GetDirectoryName(ucdFolder)!;
        Assert.Equal("artifacts", Path.GetFileName(artifactsFolder));
        var repository = Path.GetDirectoryName(artifactsFolder)!;
        Assert.True(File.Exists(Path.Combine(repository, "Toykhan.Hattat.slnx")));
    }

    [Fact]
    public void A_missing_file_is_an_error_that_says_how_to_fetch_it()
    {
        var error = Assert.Throws<InvalidOperationException>(() => UcdFiles.Path("NoSuchFile.txt"));

        Assert.Equal("Unicode test file NoSuchFile.txt is missing. Run: bash tools/unicode/fetch.sh --tests", error.Message);
    }
}
