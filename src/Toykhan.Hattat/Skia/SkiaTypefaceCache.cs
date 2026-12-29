using SkiaSharp;
using Toykhan.Hattat.Documents;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// The Skia typefaces of the fonts that the pages of a document use: one for each font face, made when the cache is, and released when it is
/// disposed. For a PDF the typeface of a face is a subset of the font with the glyphs that all the pages use together, so that the file
/// has the font once and only with what it draws; for a page image it is the whole font, which costs no time to subset and is drawn the same.
/// </summary>
/// <remarks>
/// A cache is made, used and disposed by one operation on one thread. Everything that needs a <see cref="FontFace"/> is done when the cache is
/// made, so drawing with it does not touch a font again: a font collection that is disposed meanwhile does not end a save in the middle of a file. What is
/// given to Skia is always a copy of the bytes of the font (<see cref="SkiaTypefaceFactory"/>), so that the garbage collector is free to move them.
/// </remarks>
internal sealed class SkiaTypefaceCache : IDisposable
{
    private readonly Dictionary<FontFace, Entry> _entries = new(ReferenceEqualityComparer.Instance);
    private bool _disposed;

    /// <summary>Makes the typefaces of all the faces that the glyph runs of the pages use, those in groups too.</summary>
    /// <param name="pages">The display lists of the pages.</param>
    /// <param name="subset">Whether a typeface is a subset of its font with the glyphs that the runs use, or the whole font.</param>
    /// <exception cref="ObjectDisposedException">The font collection of a face has been disposed.</exception>
    /// <exception cref="HattatFontException">The font cannot be subset, or Skia cannot read it.</exception>
    public SkiaTypefaceCache(IReadOnlyList<DisplayList> pages, bool subset)
        : this(pages, subset, onTypeface: null)
    {
    }

    /// <summary>The same, and <paramref name="onTypeface"/> is called with each typeface that is made, as soon as the cache has it (for tests).</summary>
    internal SkiaTypefaceCache(IReadOnlyList<DisplayList> pages, bool subset, Action<SKTypeface>? onTypeface)
    {
        ArgumentNullException.ThrowIfNull(pages);
        IsSubset = subset;

        // What each face is needed for, in the order in which the faces are first used, so that the typefaces are made in the same order each time.
        var uses = new List<Use>();
        var index = new Dictionary<FontFace, int>(ReferenceEqualityComparer.Instance);
        foreach (var page in pages)
        {
            foreach (var item in DisplayItemTree.All(page.Items))
            {
                if (item is not GlyphRunItem { Run: var run })
                {
                    continue;
                }

                if (!index.TryGetValue(run.Face, out var at))
                {
                    at = uses.Count;
                    index.Add(run.Face, at);
                    uses.Add(new Use(run.Face));
                }

                uses[at].Glyphs.UnionWith(run.GlyphIds);
                uses[at].NeedsBlankGlyph |= SkiaGlyphRunPainter.HasLoneGlyphZero(run);
            }
        }

        try
        {
            foreach (var use in uses)
            {
                var blank = SkiaGlyphRunPainter.BlankGlyphOf(use.Face);
                if (use.NeedsBlankGlyph)
                {
                    use.Glyphs.Add((ushort)blank);
                }

                var typeface = subset ? Subset(use.Face, use.Glyphs) : WholeFont(use.Face);
                _entries.Add(use.Face, new Entry(typeface, blank));
                onTypeface?.Invoke(typeface);
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    /// <summary>Whether the typefaces are subsets of their fonts.</summary>
    public bool IsSubset { get; }

    /// <summary>The typeface of a face.</summary>
    /// <exception cref="ObjectDisposedException">The cache has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is null.</exception>
    /// <exception cref="ArgumentException">The face is not used by the pages that the cache was made for.</exception>
    public SKTypeface Get(FontFace face) => Find(face).Typeface;

    /// <summary>The glyph that is drawn with a glyph 0 that is alone in its cluster (see <see cref="SkiaGlyphRunPainter"/>): the space of the face, or 0 if it has none.</summary>
    /// <exception cref="ObjectDisposedException">The cache has been disposed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is null.</exception>
    /// <exception cref="ArgumentException">The face is not used by the pages that the cache was made for.</exception>
    public int BlankGlyph(FontFace face) => Find(face).BlankGlyph;

    /// <summary>Releases the typefaces. It may be called more than once.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var entry in _entries.Values)
        {
            entry.Typeface.Dispose();
        }

        _entries.Clear();
    }

    private Entry Find(FontFace face)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(face);
        return _entries.TryGetValue(face, out var entry)
            ? entry
            : throw new ArgumentException("The font face is not one that the pages of the cache use.", nameof(face));
    }

    private static SKTypeface Subset(FontFace face, HashSet<ushort> glyphs) =>
        SkiaTypefaceFactory.Create(FontSubsetter.Subset(face, glyphs), 0);

    // The lease makes a face that has been disposed fail here, as the subsetter does, and keeps the face while its bytes are copied.
    private static SKTypeface WholeFont(FontFace face)
    {
        using var lease = face.Acquire();
        return SkiaTypefaceFactory.Create(face.Data, face.FaceIndex);
    }

    private sealed record Entry(SKTypeface Typeface, int BlankGlyph);

    private sealed class Use(FontFace face)
    {
        public FontFace Face { get; } = face;

        public HashSet<ushort> Glyphs { get; } = [];

        public bool NeedsBlankGlyph { get; set; }
    }
}
