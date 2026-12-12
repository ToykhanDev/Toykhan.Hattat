using System.Globalization;
using Xunit.Sdk;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// The tests in LengthTests and FontCollectionTests that run under the Turkish culture (tr-TR) can only fail, and so only
/// mean something, when the run has real Turkish culture data. Where it is missing they either throw (in the
/// globalization-invariant mode only the invariant culture exists, as on an image without ICU) or, if PredefinedCulturesOnly
/// is switched off to make them run, they pass for any code, because the culture called tr-TR then follows the rules of the
/// invariant culture. This test fails in both cases, and says what to do.
/// </summary>
public class TurkishCultureTests
{
    private const string Remedy =
        "The culture tests need real Turkish culture data: run with ICU and without the globalization-invariant mode " +
        "(on Alpine: install icu-libs and icu-data-full, and set DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false). " +
        "Switching PredefinedCulturesOnly off is no remedy: tr-TR then follows the rules of the invariant culture, and the " +
        "culture tests pass for any code.";

    [Fact]
    public void The_Turkish_culture_has_its_own_rules_so_the_culture_tests_can_fail()
    {
        CultureInfo turkish;
        try
        {
            turkish = new CultureInfo("tr-TR");
        }
        catch (CultureNotFoundException exception)
        {
            throw new XunitException($"tr-TR does not exist in this run. {Remedy}", exception);
        }

        // The dotted and the dotless i: the rule that lets a comparison that follows the culture take "ARABIC" for another
        // word than "Arabic".
        var upper = turkish.TextInfo.ToUpper("i");
        var lower = turkish.TextInfo.ToLower("I");
        Assert.True(
            upper == "\u0130" && lower == "\u0131",
            $"tr-TR has the case rules of the invariant culture: the upper case of 'i' is U+{(int)upper[0]:X4} (expected U+0130) " +
            $"and the lower case of 'I' is U+{(int)lower[0]:X4} (expected U+0131). {Remedy}");

        // The decimal comma: what a number formatted with the current culture would show.
        var separator = turkish.NumberFormat.NumberDecimalSeparator;
        Assert.True(separator == ",", $"The decimal separator of tr-TR is '{separator}' (expected a comma). {Remedy}");
    }
}
