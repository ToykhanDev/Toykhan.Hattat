using System.Globalization;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Tests.Support;

namespace Toykhan.Hattat.Tests.Documents;

/// <summary>
/// What an address of a link is written as, and which addresses are refused. The punycode values were made with another implementation
/// (the punycode codec of Python). Characters outside ASCII are written as escapes, so that composed and decomposed forms can be told apart.
/// </summary>
public class LinkAddressTests
{
    private static void Is(string expected, string uri) => OrdinalAssert.Equal([expected], [LinkAddress.ToAscii(uri)]);

    private static string Refused(string uri)
    {
        var error = Assert.Throws<ArgumentException>(() => LinkAddress.ToAscii(uri));
        Assert.Equal("uri", error.ParamName);
        return error.Message;
    }

    [Theory]
    [InlineData("https://example.com/\U000000E7?q=\U0000015F", "https://example.com/%C3%A7?q=%C5%9F")]
    [InlineData("https://kitap\U000000E7\U00000131.example/", "https://xn--kitap-2ra23c.example/")]
    [InlineData("https://example.com/%C3%A7", "https://example.com/%C3%A7")]
    [InlineData("https://example.com/a%20b?x=1&y=%", "https://example.com/a%20b?x=1&y=%")]
    [InlineData("https://example.com/#\U000000E7", "https://example.com/#%C3%A7")]
    [InlineData("https://example.com/\U0001F4DA", "https://example.com/%F0%9F%93%9A")]
    [InlineData("https://example.com/c\U00000327", "https://example.com/c%CC%A7")]
    [InlineData("https://example.com/\U0000200B\U0000202E", "https://example.com/%E2%80%8B%E2%80%AE")]
    public void The_path_is_percent_encoded_and_the_server_name_is_punycode(string uri, string expected) => Is(expected, uri);

    [Theory]
    [InlineData("HTTPS://Example.COM/Shelf")]
    [InlineData("http://EXAMPLE.com:8080/a/b?c=d#e")]
    [InlineData("https://user:pa%40ss@Example.com/")]
    [InlineData("https://[2001:DB8::1]:443/x")]
    [InlineData("https://[::1]")]
    [InlineData("https://example.com.")]
    [InlineData("https://example.com.:80/")]
    [InlineData("https://under_score.-hyphen-.example")]
    [InlineData("https://xn--kitap-2ra23c.example/{}|^`'()")]
    [InlineData("MailTo:Orders@Example.com?subject=Order%201")]
    [InlineData("mailto:?subject=shelf")]
    [InlineData("TEL:+90-555-000-00-00")]
    public void An_address_in_ascii_is_not_changed(string uri) => Is(uri, uri);

    [Theory]
    [InlineData("https://stra\U000000DFe.example", "https://xn--strae-oqa.example")]
    [InlineData("https://\U00000645\U00000643\U0000062A\U00000628\U00000629.example", "https://xn--ngbcb3hj.example")]
    [InlineData("https://\U000003BF\U000003B4\U000003BF\U000003C2.example", "https://xn--pxavbm.example")]
    [InlineData("https://\U00004E66\U00005E97.example", "https://xn--1jqq80b.example")]
    [InlineData("https://\U00000131.example", "https://xn--cfa.example")]
    [InlineData("https://\U0000043A\U0000043D\U00000438\U00000433\U00000430.example", "https://xn--80afohp.example")]
    [InlineData("https://\U0000CC45.example", "https://xn--pu6b.example")]
    [InlineData("https://\U00003042\U000030FC.example", "https://xn--l8j6u.example")]
    [InlineData("https://Raf-\U000000E7.Books.Example", "https://xn--raf--3oa.Books.Example")]
    [InlineData("https://RAF-\U000000E7.example", "https://xn--raf--3oa.example")]
    [InlineData("http://orders@\U000000E7.example:81/\U000000E7", "http://orders@xn--7ca.example:81/%C3%A7")]
    [InlineData("https://\U000000E7@example.com", "https://%C3%A7@example.com")]
    [InlineData("https://a@b@\U000000E7.example?x", "https://a@b@xn--7ca.example?x")]
    [InlineData("HtTp://\U000000E7.example.", "HtTp://xn--7ca.example.")]
    // Greek with the iota and the upsilon that have two marks, and Urdu with its three letters that have a small mark above.
    [InlineData("https://\U000003BC\U000003B1\U00000390\U000003BF\U000003C5.example", "https://xn--owa9d6ao4a.example")]
    [InlineData("https://\U00000390\U000003B0.example", "https://xn--owa8d.example")]
    [InlineData("https://\U00000679\U000006CC\U00000644\U000006CC.example", "https://xn--ghb9h7jb.example")]
    [InlineData("https://\U00000688\U00000627\U000006A9.example", "https://xn--mgb7qqd.example")]
    [InlineData("https://\U00000691.example", "https://xn--njb.example")]
    [InlineData("https://\U000006C2\U000006C3\U000006D3\U000006C0.example", "https://xn--zkbdd8d.example")]
    // Persian, Hebrew, Armenian, Vietnamese and Romanian.
    [InlineData("https://\U0000067E\U00000627\U000006A9.example", "https://xn--mgb7owe.example")]
    [InlineData("https://\U000005E9\U000005DC\U000005D5\U000005DD.example", "https://xn--9dbne9b.example")]
    [InlineData("https://\U00000570\U00000561\U00000575.example", "https://xn--y9a3aq.example")]
    [InlineData("https://vi\U00001EC7t.example", "https://xn--vit-5kz.example")]
    [InlineData("https://\U00000219tiin\U0000021B\U00000103.example", "https://xn--tiin-3sa77nsa.example")]
    // The names of RFC 3492, section 7.1 (Chinese, Hebrew, Russian, Arabic): they are long enough for the bias of the encoding to matter.
    [InlineData(
        "https://\U00004ED6\U00004EEC\U00004E3A\U00004EC0\U00004E48\U00004E0D\U00008BF4\U00004E2D\U00006587.example",
        "https://xn--ihqwcrb4cv8a8dqg056pqjye.example")]
    [InlineData(
        "https://\U000005DC\U000005DE\U000005D4\U000005D4\U000005DD\U000005E4\U000005E9\U000005D5\U000005D8\U000005DC\U000005D0" +
        "\U000005DE\U000005D3\U000005D1\U000005E8\U000005D9\U000005DD\U000005E2\U000005D1\U000005E8\U000005D9\U000005EA.example",
        "https://xn--4dbcagdahymbxekheh6e0a7fei0b.example")]
    [InlineData(
        "https://\U0000043F\U0000043E\U00000447\U00000435\U0000043C\U00000443\U00000436\U00000435\U0000043E\U0000043D\U00000438\U0000043D\U00000435" +
        "\U00000433\U0000043E\U00000432\U0000043E\U00000440\U0000044F\U00000442\U0000043F\U0000043E\U00000440\U00000443\U00000441\U00000441" +
        "\U0000043A\U00000438.example",
        "https://xn--b1abfaaepdrnnbgefbadotcwatmq2g4l.example")]
    [InlineData(
        "https://\U00000644\U0000064A\U00000647\U00000645\U00000627\U00000628\U0000062A\U00000643\U00000644\U00000645\U00000648\U00000634" +
        "\U00000639\U00000631\U00000628\U0000064A\U0000061F.example",
        null)]
    public void A_server_name_outside_ascii_is_punycode(string uri, string? expected)
    {
        if (expected is null)
        {
            Refused(uri); // the Arabic question mark is not a letter
        }
        else
        {
            Is(expected, uri);
        }
    }

    // Every character outside ASCII that a server name may have, as ranges of code points (first, last, step). The list is written down here and not
    // taken from the code: a list that grows can send a link to another server (a capital that is not made small first), and one that shrinks refuses
    // names that were accepted. Each of them is small or has no case, is kept by NFKC and by the mapping of UTS 46, and is valid in IDNA 2008.
    private static readonly (int First, int Last, int Step)[] NameLetters =
    [
        (0x00DF, 0x00F6, 1), (0x00F8, 0x00FF, 1), (0x0101, 0x0131, 2), (0x0135, 0x0137, 2), (0x0138, 0x0138, 1), (0x013A, 0x013E, 2),
        (0x0142, 0x0148, 2), (0x014B, 0x0177, 2), (0x017A, 0x017E, 2), (0x01A1, 0x01A1, 1), (0x01B0, 0x01B0, 1), (0x0219, 0x021B, 2),
        (0x0259, 0x0259, 1), (0x0390, 0x0390, 1), (0x03AC, 0x03CE, 1), (0x0430, 0x045F, 1), (0x0461, 0x0481, 2), (0x048B, 0x04BF, 2),
        (0x04D1, 0x052F, 2), (0x0561, 0x0586, 1), (0x05D0, 0x05EA, 1), (0x0621, 0x063A, 1), (0x0641, 0x064A, 1), (0x0660, 0x0669, 1),
        (0x0679, 0x0679, 1), (0x067E, 0x067E, 1), (0x0686, 0x0686, 1), (0x0688, 0x0688, 1), (0x0691, 0x0691, 1), (0x0698, 0x0698, 1),
        (0x06A9, 0x06A9, 1), (0x06AF, 0x06AF, 1), (0x06BA, 0x06BA, 1), (0x06BE, 0x06BE, 1), (0x06C0, 0x06C3, 1), (0x06CC, 0x06CC, 1),
        (0x06D2, 0x06D3, 1), (0x06F0, 0x06F9, 1), (0x1E01, 0x1E95, 2), (0x1EA1, 0x1EFF, 2), (0x3005, 0x3005, 1), (0x3041, 0x3096, 1),
        (0x30A1, 0x30FA, 1), (0x30FC, 0x30FC, 1), (0x3400, 0x4DBF, 1), (0x4E00, 0x9FFF, 1), (0xAC00, 0xD7A3, 1),
    ];

    [Fact]
    public void The_characters_outside_ascii_that_a_server_name_may_have_are_those_of_the_list()
    {
        var expected = new List<int>();
        foreach (var (first, last, step) in NameLetters)
        {
            for (var c = first; c <= last; c += step)
            {
                expected.Add(c);
            }
        }

        var accepted = new List<int>();
        for (var c = 0x80; c <= 0xFFFF; c++)
        {
            if (char.IsSurrogate((char)c))
            {
                continue;
            }

            try
            {
                var ascii = LinkAddress.ToAscii("https://" + (char)c);
                Assert.StartsWith("https://xn--", ascii, StringComparison.Ordinal);
                accepted.Add(c);
            }
            catch (ArgumentException)
            {
                // Refused: not in the list.
            }
        }

        Assert.Equal(expected, accepted);
    }

    [Theory]
    [InlineData("mailto:sipari\U0000015F@kitap\U000000E7\U00000131.example", "mailto:sipari%C5%9F@kitap%C3%A7%C4%B1.example")]
    [InlineData("tel:\U000000E7", "tel:%C3%A7")]
    public void A_mailto_or_tel_address_is_percent_encoded_as_a_whole(string uri, string expected) => Is(expected, uri);

    // Letters that systems map in different ways (or that are not in the list of the library) are refused and never guessed.
    [Theory]
    [InlineData("https://K\U00000130TAP\U000000C7I.example")]
    [InlineData("https://\U00000130.example")]
    [InlineData("https://\U000000C7.example")]
    [InlineData("https://\U0000039F\U00000394.example")]
    [InlineData("https://\U0000015Eelf.example")]
    [InlineData("https://\U0000011Eelf.example")]
    [InlineData("https://\U0000014A.example")]
    [InlineData("https://\U00000386.example")]
    [InlineData("https://\U00000400.example")]
    [InlineData("https://\U00000416.example")]
    [InlineData("https://\U00000531.example")]
    [InlineData("https://\U00001EA0.example")]
    [InlineData("https://\U00001E9E.example")]
    [InlineData("https://c\U00000327.example")]
    [InlineData("https://\U00000301a.example")]
    [InlineData("https://\U0000FF21\U0000FF42.example")]
    [InlineData("https://\U0000FB01.example")]
    [InlineData("https://\U0000017F.example")]
    [InlineData("https://\U00000133.example")]
    [InlineData("https://\U00000140.example")]
    [InlineData("https://\U00000149.example")]
    [InlineData("https://\U00000587.example")]
    [InlineData("https://a\U0000200D\U000000E9.example")]
    [InlineData("https://a\U000000AD\U000000E9.example")]
    [InlineData("https://\U00004E66\U00003002example")]
    [InlineData("https://\U0001F4DA.example")]
    [InlineData("https://\U00000378.example")]
    [InlineData("https://xn--\U000000E7.example")]
    [InlineData("https://XN--\U000000E7.example")]
    [InlineData("https://a!\U000000E7.example")]
    [InlineData("https://%41\U000000E7.example")]
    [InlineData("https://[\U000000E7]/")]
    public void A_server_name_that_cannot_be_written_the_same_everywhere_is_refused(string uri) =>
        Assert.Contains("write the host in its ASCII form", Refused(uri), StringComparison.Ordinal);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("JavaScript:alert(1)")]
    [InlineData("file:///etc/hosts")]
    [InlineData("data:text/html,x")]
    [InlineData("ftp://example.com/")]
    [InlineData("example.com:80/x")]
    [InlineData("example.com")]
    [InlineData("/shelf/1")]
    [InlineData("../shelf")]
    [InlineData("//example.com/")]
    [InlineData("")]
    [InlineData(":")]
    [InlineData("https\U00000131://example.com")]
    public void An_address_without_an_allowed_scheme_is_refused(string uri) =>
        Assert.Contains("http, https, mailto", Refused(uri), StringComparison.Ordinal);

    [Theory]
    [InlineData("https:example.com")]
    [InlineData("https:/example.com")]
    [InlineData("http:")]
    public void A_web_address_needs_two_slashes(string uri) => Assert.Contains("//", Refused(uri), StringComparison.Ordinal);

    [Theory]
    [InlineData("https://")]
    [InlineData("https:///shelf")]
    [InlineData("https://?q")]
    [InlineData("https://#a")]
    [InlineData("https://user@")]
    [InlineData("https://:80/")]
    [InlineData("https://[]/")]
    public void A_web_address_needs_a_server_name(string uri) => Assert.Contains("no server name", Refused(uri), StringComparison.Ordinal);

    [Theory]
    [InlineData("https://a..b/")]
    [InlineData("https://.example/")]
    [InlineData("https://example../")]
    [InlineData("https://./")]
    public void A_server_name_has_no_empty_part(string uri) => Assert.Contains("empty part", Refused(uri), StringComparison.Ordinal);

    [Theory]
    [InlineData("https://[::1/")]
    [InlineData("https://[::1]x/")]
    public void A_bracket_of_a_server_address_is_closed_and_followed_by_a_colon_or_nothing(string uri) =>
        Assert.Contains("bracket", Refused(uri), StringComparison.Ordinal);

    // After the server name a colon is followed by ASCII digits or by nothing; how many digits and how large the number is are not looked at.
    [Theory]
    [InlineData("https://a.example:/x")]
    [InlineData("https://a.example:")]
    [InlineData("https://a.example:0")]
    [InlineData("https://a.example:99999999999/x")]
    [InlineData("https://user:secret@a.example:80?q")]
    [InlineData("https://[::1]:/x")]
    [InlineData("https://[::1]:8080#a")]
    public void The_number_after_the_server_name_is_of_ascii_digits_or_empty(string uri) => Is(uri, uri);

    [Theory]
    [InlineData("https://a.example:80a")]
    [InlineData("https://a.example:\U0000FF18\U0000FF10")]
    [InlineData("https://a.example:\U00000668\U00000660")]
    [InlineData("https://a.example:-1")]
    [InlineData("https://a.example:+1/x")]
    [InlineData("https://a.example:80:90")]
    [InlineData("https://\U000000E7.example:x/")]
    [InlineData("https://[::1]:80a")]
    [InlineData("https://[::1]:-1/")]
    [InlineData("https://[::1]::")]
    public void Anything_else_after_the_colon_of_the_server_name_is_refused(string uri) =>
        Assert.Contains("the number after the server name", Refused(uri), StringComparison.Ordinal);

    // The reason that is given is true of the character that is refused, whether or not systems write it in one way.
    [Theory]
    [InlineData("https://a!\U000000E7.example", "not in the list of those that are written in the same way")]
    [InlineData("https://\U00000768.example", "not in the list of those that are written in the same way")]
    [InlineData("https://xn--\U000000E7.example", "begins with xn-- and has a character outside ASCII")]
    [InlineData("https://[\U000000E7]/", "in brackets has a character outside ASCII")]
    public void The_reason_for_refusing_a_server_name_is_true_of_it(string uri, string reason) =>
        Assert.Contains(reason, Refused(uri), StringComparison.Ordinal);

    // A capital letter outside ASCII is not mapped to its small one: the name is refused, and the message says what to write instead.
    [Fact]
    public void A_server_name_with_a_capital_letter_outside_ascii_is_refused_with_the_way_to_write_it()
    {
        var message = Refused("https://\U000000C7\U00000131nar.example");

        Assert.Contains("write it in lower case", message, StringComparison.Ordinal);
        Assert.Contains("in its ASCII form (xn--)", message, StringComparison.Ordinal);
        Is("https://xn--nar-1la48a.example", "https://\U000000E7\U00000131nar.example");
    }

    [Theory]
    [InlineData("mailto:")]
    [InlineData("tel:")]
    public void A_mailto_or_tel_address_needs_something_after_the_scheme(string uri) =>
        Assert.Contains("nothing after", Refused(uri), StringComparison.Ordinal);

    [Fact]
    public void A_part_of_a_server_name_is_at_most_63_characters_in_its_ascii_form()
    {
        var label = new string('a', 63);
        Is($"https://{label}.example", $"https://{label}.example");
        Assert.Contains("63", Refused($"https://a{label}.example"), StringComparison.Ordinal);

        // 55 letters a and one e acute are 63 characters of punycode, 56 are 64.
        Is($"https://xn--{new string('a', 55)}-u3e.example", $"https://{new string('a', 55)}\U000000E9.example");
        Assert.Contains("63", Refused($"https://{new string('a', 56)}\U000000E9.example"), StringComparison.Ordinal);
        Assert.Contains("63", Refused($"https://{new string('\U000000E9', 5000)}.example"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_server_name_is_at_most_253_characters_in_its_ascii_form()
    {
        var label = new string('a', 63);
        var longest = $"{label}.{label}.{label}.{new string('a', 61)}";
        Assert.Equal(253, longest.Length);

        Is($"https://{longest}", $"https://{longest}");
        Is($"https://{longest}./", $"https://{longest}./");
        Assert.Contains("253", Refused($"https://{longest}a"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://example.com/a b")]
    [InlineData(" https://example.com")]
    [InlineData("https://example.com ")]
    [InlineData("https://example.com/\n")]
    [InlineData("https://example.com/\r\n")]
    [InlineData("https://example.com/\t")]
    [InlineData("https://example.com/\0")]
    [InlineData("https://example.com/\U0000007F")]
    [InlineData("https://example.com/\U00000085")]
    [InlineData("https://example.com/\U0000009F")]
    [InlineData("https://example.com/\U000000A0")]
    [InlineData("https://example.com/\U00002003")]
    [InlineData("https://example.com/\U00002028")]
    [InlineData("https://example.com/\U00002029")]
    [InlineData("https://example.com/\U00003000")]
    [InlineData("https://example.com\\@example.org")]
    [InlineData("https://example.com/<a>")]
    [InlineData("https://example.com/>")]
    [InlineData("https://example.com/\"")]
    [InlineData("mailto:a b@example.com")]
    public void A_space_a_control_character_or_a_delimiter_is_refused(string uri) => Refused(uri);

    [Fact]
    public void A_surrogate_without_its_pair_is_refused()
    {
        // Made here: a lone surrogate cannot be written in the data of a theory.
        foreach (var uri in new[] { "https://example.com/" + (char)0xD800, "https://example.com/" + (char)0xDC00 + "a", "tel:" + (char)0xD800 + "1" })
        {
            Assert.Contains("surrogate", Refused(uri), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void An_address_is_at_most_8000_characters_in_its_ascii_form()
    {
        var longest = "https://example.com/" + new string('a', 7980);
        Is(longest, longest);
        Assert.Contains("8000", Refused(longest + "a"), StringComparison.Ordinal);

        // Each e acute is 6 characters once encoded.
        Is("tel:" + string.Concat(Enumerable.Repeat("%C3%A9", 1332)) + "1234", "tel:" + new string('\U000000E9', 1332) + "1234");
        Assert.Contains("8000", Refused("tel:" + new string('\U000000E9', 1333)), StringComparison.Ordinal);
    }

    [Fact]
    public void The_message_says_why_and_does_not_repeat_the_address()
    {
        foreach (var uri in new[]
        {
            "javascript:secretword", "https://example.com/secretword x", "https://secretword..example", "https://Secretword\U000000C7.example",
            "https:secretword", "https://[secretword", "https://secretword@", "https://a.example:secretword", "https://[::1]:secretword",
            "https://example.com/secretword" + new string('a', 8000),
        })
        {
            Assert.DoesNotContain("secretword", Refused(uri), StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Null_is_refused() => Assert.Throws<ArgumentNullException>("uri", () => LinkAddress.ToAscii(null!));

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("az-Latn-AZ")]
    public void The_culture_of_the_thread_changes_nothing(string name)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(name);
            Is("MAILTO:INFO@EXAMPLE.COM", "MAILTO:INFO@EXAMPLE.COM");
            Is("TEL:1", "TEL:1");
            Is("HTTPS://xn--raf--3oa.EXAMPLE", "HTTPS://RAF-\U000000E7.EXAMPLE");
            Is("https://xn--i-fka.example", "https://I\U00000131.example");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    // The table of the process that runs without the culture and Unicode data of the system: an address, and what it is written as (null if refused).
    private static readonly (string Uri, string? Ascii)[] WithoutGlobalization =
    [
        ("https://kitap\U000000E7\U00000131.example/\U0000015F", "https://xn--kitap-2ra23c.example/%C5%9F"),
        ("HTTPS://RAF-\U000000E7.EXAMPLE", "HTTPS://xn--raf--3oa.EXAMPLE"),
        ("https://stra\U000000DFe.example", "https://xn--strae-oqa.example"),
        ("https://\U000003BF\U000003B4\U000003BF\U000003C2.example", "https://xn--pxavbm.example"),
        ("https://\U00000679\U000006CC\U00000644\U000006CC.example", "https://xn--ghb9h7jb.example"),
        ("https://\U00004E66\U00005E97.example", "https://xn--1jqq80b.example"),
        ("mailto:sipari\U0000015F@example.com", "mailto:sipari%C5%9F@example.com"),
        ("MAILTO:INFO@EXAMPLE.COM", "MAILTO:INFO@EXAMPLE.COM"),
        ("https://K\U00000130TAP.example", null),
        ("https://c\U00000327.example", null),
        ("https://\U000000C7.example", null),
    ];

    /// <summary>What the process of <see cref="An_address_is_written_the_same_without_the_globalization_of_the_system"/> writes.</summary>
    internal static void WriteWithoutGlobalization(TextWriter output)
    {
        // Without the data of the system only the invariant culture can be made: this says that the process really runs that way.
        try
        {
            _ = new CultureInfo("tr-TR");
            output.WriteLine("with globalization");
        }
        catch (CultureNotFoundException)
        {
            output.WriteLine("invariant");
        }

        foreach (var (uri, _) in WithoutGlobalization)
        {
            try
            {
                output.WriteLine(LinkAddress.ToAscii(uri));
            }
            catch (ArgumentException)
            {
                output.WriteLine("refused");
            }
        }
    }

    // InvariantGlobalization is read when a process starts, so the addresses are written by a process of their own.
    [Fact]
    public void An_address_is_written_the_same_without_the_globalization_of_the_system()
    {
        var lines = ChildProcess.Run(
            new Dictionary<string, string>
            {
                [global::StartupHook.InvariantAddressVariable] = "1",
                ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1",
            });

        OrdinalAssert.Equal(["invariant", .. WithoutGlobalization.Select(row => row.Ascii ?? "refused")], lines);
        foreach (var (uri, ascii) in WithoutGlobalization)
        {
            if (ascii is null)
            {
                Refused(uri);
            }
            else
            {
                Is(ascii, uri);
            }
        }
    }

    // The process test sees only the addresses of its table. For every other address: nothing that reads culture or Unicode data of the system
    // is called.
    [Fact]
    public void No_call_depends_on_the_globalization_of_the_system()
    {
        var calls = IlCalls.CalledBy(typeof(LinkAddress));

        Assert.NotEmpty(calls);
        Assert.DoesNotContain(calls, call => call.StartsWith("System.Globalization.", StringComparison.Ordinal));
        foreach (var name in new[]
        {
            "Normalize", "IsNormalized", "ToLower", "ToUpper", "ToLowerInvariant", "ToUpperInvariant", "IsLetter", "IsLower", "GetUnicodeCategory",
        })
        {
            Assert.DoesNotContain(calls, call => call.EndsWith("." + name, StringComparison.Ordinal));
        }
    }
}
