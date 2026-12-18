using System.Runtime.CompilerServices;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Text.Layout;

/// <summary>
/// Measures how far the ink of a line goes above its baseline and below it. The ink of a glyph is the box that the font gives for it, which
/// is what HarfBuzz reads at the size of the run (the box stored with the glyph in a TrueType font, the box of the points of the outline in a CFF
/// font): not the outline itself, which can be a little outside it or inside it. The box is moved by the offset that the shaper gave the glyph
/// from the baseline (so a mark that stands above a letter is counted where it stands). Every glyph of every fragment of the line counts, whatever
/// its font, and so does the ellipsis of a line that is cut. A glyph that has no box (a space) has no ink. The bounds of a glyph are asked of the
/// font once and kept with the face, so a layout does not call into HarfBuzz for the glyphs that an earlier one has used.
/// </summary>
internal static class InkMeter
{
    // A bound is taken outward to a whole 1/64 of a point. A value that is a whole number of steps can come out a little above it: the scale
    // (size * 64 / units per em) is a double product, and the offsets of the glyphs that the shaper gives are floats. A thousandth of a step is
    // taken off before the rounding, so that this noise does not widen the bound; a box that is further past a step than that is taken to the next.
    private const double Noise = 1.0 / 1024;

    private const double Limit = 1e15;

    private static readonly ConditionalWeakTable<FontFace, FaceInk> Faces = new();

    /// <summary>
    /// How far the ink of the line goes above its baseline and below it, in 1/64 of a point, each taken outward to a whole number. A bound is
    /// negative when all of the ink is on the other side of the baseline (a line of a lone hyphen has no ink under its baseline). A line that
    /// has no ink gives 0 and 0.
    /// </summary>
    public static (long Up, long Down) Measure(LayoutLine line)
    {
        var up = double.NegativeInfinity;
        var down = double.NegativeInfinity;
        FontFace? face = null;
        FaceInk? known = null;
        var fragments = line.Fragments;
        for (var f = 0; f < fragments.Count; f++)
        {
            var run = fragments[f].Run;
            if (!ReferenceEquals(face, run.Face))
            {
                face = run.Face;
                known = Faces.GetOrCreateValue(face);
            }

            var scale = run.SizePt * (double)Fixed.One / face.UnitsPerEm;
            for (var i = 0; i < run.GlyphIds.Length; i++)
            {
                if (!known!.TryGet(face, run.GlyphIds[i], out var top, out var bottom))
                {
                    continue;
                }

                var lift = run.Y[i] * (double)Fixed.One;
                up = Math.Max(up, lift + (top * scale));
                down = Math.Max(down, -lift - (bottom * scale));
            }
        }

        return double.IsNegativeInfinity(up) || double.IsNaN(up) || double.IsNaN(down) ? (0, 0) : (Outward(up), Outward(down));
    }

    private static long Outward(double steps) => (long)Math.Ceiling(Math.Clamp(steps, -Limit, Limit) - Noise);

    /// <summary>
    /// The boxes of the glyphs of a face, in font units with up positive (the highest point of a glyph and its lowest), in pages
    /// of 256 glyphs that are made when a glyph of the page is first asked for. An entry is one number that a thread writes and reads whole, so a
    /// layout on another thread sees a glyph as unknown or as known, and two threads that ask for the same glyph at once get the same answer.
    /// </summary>
    private sealed class FaceInk
    {
        private const int PageBits = 8;
        private const int PageSize = 1 << PageBits;

        // A glyph that has not been asked for, and one that has no box. A real glyph has its top and bottom in the two halves of its number.
        private const long Unknown = 0;
        private const long NoInk = 1;

        private readonly long[]?[] _pages = new long[]?[(ushort.MaxValue + 1) >> PageBits];

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool TryGet(FontFace face, ushort glyph, out int top, out int bottom)
        {
            var entry = Unknown;
            if (Volatile.Read(ref _pages[glyph >> PageBits]) is { } page)
            {
                entry = Volatile.Read(ref page[glyph & (PageSize - 1)]);
            }

            if (entry == Unknown)
            {
                entry = Fill(face, glyph);
            }

            top = (int)(entry >> 32);
            bottom = (int)entry;
            return entry != NoInk;
        }

        private long Fill(FontFace face, ushort glyph)
        {
            var page = Volatile.Read(ref _pages[glyph >> PageBits]) ?? Add(glyph >> PageBits);
            var entry = Read(face, glyph);
            Volatile.Write(ref page[glyph & (PageSize - 1)], entry);
            return entry;
        }

        private long[] Add(int index)
        {
            var page = new long[PageSize];
            return Interlocked.CompareExchange(ref _pages[index], page, null) ?? page;
        }

        private static long Read(FontFace face, ushort glyph)
        {
            using var lease = face.Acquire();
            if (!lease.HbFont.TryGetGlyphExtents(glyph, out var extents) || (extents.Width == 0 && extents.Height == 0))
            {
                return NoInk;
            }

            var entry = ((long)extents.YBearing << 32) | (uint)(extents.YBearing + extents.Height);
            return entry is Unknown or NoInk ? NoInk : entry;
        }
    }
}
