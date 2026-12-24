using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace Toykhan.Hattat.Fonts;

/// <summary>
/// Where a face puts the underline and the strikeout, and how thick they are. All values are in font units, up is positive, and each top is
/// the upper edge of its line, measured from the baseline.
/// </summary>
/// <param name="UnderlineTop">The top of the underline.</param>
/// <param name="UnderlineThickness">The thickness of the underline.</param>
/// <param name="StrikeoutTop">The top of the strikeout.</param>
/// <param name="StrikeoutThickness">The thickness of the strikeout.</param>
internal sealed record FontLineMetrics(int UnderlineTop, int UnderlineThickness, int StrikeoutTop, int StrikeoutThickness)
{
    private const uint TagPost = 0x706F7374; // 'post'
    private const uint TagOs2 = 0x4F532F32; // 'OS/2'

    // Where the values are in the tables. In both, the position is the top of the line. (The PostScript dictionary of the same name gives the
    // middle of the underline; 'post' does not.) Version 0 of 'OS/2' already has the two strikeout fields.
    private const int PostUnderlinePositionOffset = 8;
    private const int PostUnderlineThicknessOffset = 10;
    private const int Os2StrikeoutSizeOffset = 26;
    private const int Os2StrikeoutPositionOffset = 28;

    // What a face gets for a line it has no usable values for, in thousandths of an em.
    private const int DefaultThickness = 50;
    private const int DefaultUnderlineTop = -75; // the middle of the underline is then at -0.10 em
    private const int DefaultStrikeoutTop = 300;

    // A line thicker than a fifth of an em is taken to come from a damaged font.
    private const int ThickestPerEm = 5;

    // Held beside the face, not in it, and dropped with it.
    private static readonly ConditionalWeakTable<FontFace, FontLineMetrics> Cache = new();

    /// <summary>
    /// The line metrics of a face, read from its 'post' and 'OS/2' tables the first time and kept for as long as the face. A line whose
    /// table is missing or too short, whose thickness is not above zero or is above 0.2 em, or whose position is more than 1 em from the
    /// baseline, gets the default position and thickness. Safe to call from several threads.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    public static FontLineMetrics Read(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        using var lease = face.Acquire(); // a disposed face is refused here, whether it has been read or not
        return Cache.GetValue(face, ReadTables);
    }

    private static FontLineMetrics ReadTables(FontFace face)
    {
        var data = face.Data.Span;
        if (!FontMetadataReader.TryFindDirectory(data, face.FaceIndex, out var directory))
        {
            throw new HattatFontException("The font's table directory is damaged.");
        }

        var (underlineTop, underlineThickness) = ReadLine(
            data, directory, TagPost, PostUnderlinePositionOffset, PostUnderlineThicknessOffset, DefaultUnderlineTop, face.UnitsPerEm);
        var (strikeoutTop, strikeoutThickness) = ReadLine(
            data, directory, TagOs2, Os2StrikeoutPositionOffset, Os2StrikeoutSizeOffset, DefaultStrikeoutTop, face.UnitsPerEm);
        return new FontLineMetrics(underlineTop, underlineThickness, strikeoutTop, strikeoutThickness);
    }

    private static (int Top, int Thickness) ReadLine(
        ReadOnlySpan<byte> data, int directory, uint tag, int topOffset, int thicknessOffset, int defaultTop, int unitsPerEm)
    {
        if (FontMetadataReader.TryFindTable(data, directory, tag, out var table) && table.Length >= Math.Max(topOffset, thicknessOffset) + 2)
        {
            int top = BinaryPrimitives.ReadInt16BigEndian(table[topOffset..]);
            int thickness = BinaryPrimitives.ReadInt16BigEndian(table[thicknessOffset..]);
            if (thickness > 0 && thickness * ThickestPerEm <= unitsPerEm && Math.Abs(top) <= unitsPerEm)
            {
                return (top, thickness);
            }
        }

        return (InFontUnits(defaultTop, unitsPerEm), InFontUnits(DefaultThickness, unitsPerEm));
    }

    /// <summary>Thousandths of an em in font units, rounded to the nearest, halves away from zero.</summary>
    private static int InFontUnits(int thousandths, int unitsPerEm) =>
        (int)Math.Round(thousandths * (double)unitsPerEm / 1000, MidpointRounding.AwayFromZero);
}
