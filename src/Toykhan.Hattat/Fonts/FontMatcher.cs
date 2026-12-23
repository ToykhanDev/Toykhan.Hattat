using System.Collections.ObjectModel;

namespace Toykhan.Hattat.Fonts;

/// <summary>A face of a <see cref="FontCollection"/> with what was read from its tables when it was added.</summary>
internal readonly record struct RegisteredFace(FontFace Face, FontMetadata Metadata);

/// <summary>
/// Chooses the face of a font collection for a family, weight, style and character: the inside of
/// <see cref="FontCollection"/>, made when the collection is first used. Nothing in it changes afterwards, so any number of
/// threads can call it at the same time; the only lock is the short one that a face takes for the lease of a glyph lookup
/// (<see cref="FontFace.Acquire"/>), which is why text layout asks for each different character once and not for each
/// character. Once the collection is disposed, every call fails with
/// <see cref="ObjectDisposedException"/>, as does a call that reaches a face that was disposed during it.
/// </summary>
internal sealed class FontMatcher
{
    private const int MinWeight = 1;
    private const int MaxWeight = 1000;
    private const int MaxCodePoint = 0x10FFFF;

    // Family names are compared as ordinal text without regard to case, so that the result does not depend on the culture of the thread.
    private readonly Dictionary<string, Family> _families = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<FontFace, FontMetadata> _metadata = new(ReferenceEqualityComparer.Instance);
    private readonly Family[] _chain;
    private volatile bool _disposed;

    /// <summary>Groups the faces by family and resolves the names of the fallback chain, which the collection has checked.</summary>
    /// <param name="faces">The faces of the collection, in the order they were registered.</param>
    /// <param name="fallback">The registered names of the fallback families, in order.</param>
    internal FontMatcher(IReadOnlyList<RegisteredFace> faces, IReadOnlyList<string> fallback)
    {
        var groups = new Dictionary<string, List<RegisteredFace>>(StringComparer.OrdinalIgnoreCase);
        foreach (var registered in faces)
        {
            if (!groups.TryGetValue(registered.Metadata.Family, out var group))
            {
                group = [];
                groups.Add(registered.Metadata.Family, group);
            }

            group.Add(registered);
            _metadata.Add(registered.Face, registered.Metadata);
        }

        foreach (var (name, group) in groups)
        {
            _families.Add(name, new Family(group.ToArray()));
        }

        _chain = fallback.Select(name => _families[name]).ToArray();
        Fallback = new ReadOnlyCollection<string>(fallback.ToArray());
    }

    /// <summary>The names of the fallback families, in the order they are tried.</summary>
    public IReadOnlyList<string> Fallback { get; }

    /// <summary>
    /// The face of the family for the weight and style. A face of the same style is preferred (a family with only upright
    /// faces answers a request for italic with an upright one: nothing is slanted by the library); among those, the one
    /// whose weight differs least from the requested weight, the heavier one when two differ equally. Gives null when the
    /// family is not registered (the caller reports that), with <paramref name="substituted"/> false.
    /// </summary>
    /// <param name="family">The family name; case does not matter.</param>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="italic">Whether an italic face is wanted.</param>
    /// <param name="substituted">True when the face is not exactly the weight and style asked for.</param>
    /// <exception cref="ArgumentOutOfRangeException">The weight is outside 1..1000.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public FontFace? Match(string family, int weight, bool italic, out bool substituted)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(family);
        ValidateWeight(weight);
        if (!_families.TryGetValue(family, out var found))
        {
            substituted = false;
            return null;
        }

        return found.Match(weight, italic, out substituted);
    }

    /// <summary>
    /// The first face that has a glyph for the code point: of the requested family, then of each family of the fallback
    /// chain in order, each matched for the same weight and style as by <see cref="Match"/>. Gives null when no face
    /// has one (also when the code point is half of a surrogate pair, which no font has a glyph for), with
    /// <paramref name="substituted"/> false; otherwise <paramref name="substituted"/> tells whether the face found is
    /// not exactly the weight and style asked for.
    /// </summary>
    /// <param name="family">The requested family. When it is not registered, the chain is used alone.</param>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="italic">Whether an italic face is wanted.</param>
    /// <param name="codePoint">The code point, from 0 to 0x10FFFF.</param>
    /// <param name="substituted">True when the face is not exactly the weight and style asked for.</param>
    /// <exception cref="ArgumentOutOfRangeException">The weight is outside 1..1000 or the code point outside 0..0x10FFFF.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public FontFace? Resolve(string family, int weight, bool italic, int codePoint, out bool substituted)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(family);
        ValidateWeight(weight);
        if (codePoint is < 0 or > MaxCodePoint)
        {
            throw new ArgumentOutOfRangeException(nameof(codePoint), codePoint, "The code point must be from 0 to 0x10FFFF.");
        }

        _families.TryGetValue(family, out var requested);
        if (requested is not null)
        {
            var face = requested.Match(weight, italic, out substituted);
            if (face.TryGetGlyph(codePoint, out _))
            {
                return face;
            }
        }

        foreach (var candidate in _chain)
        {
            if (ReferenceEquals(candidate, requested))
            {
                continue; // tried already
            }

            var face = candidate.Match(weight, italic, out substituted);
            if (face.TryGetGlyph(codePoint, out _))
            {
                return face;
            }
        }

        substituted = false;
        return null;
    }

    /// <summary>
    /// The face the text of a style is measured and drawn with, and the one whose placeholder glyph stands for a character
    /// that no face has: that of the requested family, or when that is not registered the first family of the fallback
    /// chain (with <paramref name="familyFound"/> false: the caller reports a missing family).
    /// </summary>
    /// <param name="family">The requested family; case does not matter.</param>
    /// <param name="weight">The weight, from 1 to 1000.</param>
    /// <param name="italic">Whether an italic face is wanted.</param>
    /// <param name="familyFound">True when the requested family is registered.</param>
    /// <param name="substituted">True when the face is not exactly the weight and style asked for.</param>
    /// <exception cref="HattatFontException">The family is not registered and there is no fallback chain.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The weight is outside 1..1000.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public FontFace MatchPrimary(string family, int weight, bool italic, out bool familyFound, out bool substituted)
    {
        var face = Match(family, weight, italic, out substituted);
        familyFound = face is not null;
        if (face is not null)
        {
            return face;
        }

        if (_chain.Length == 0)
        {
            throw new HattatFontException(
                $"No font of the family '{MessageText.Name(family)}' is registered, and there is no fallback family to use instead.");
        }

        return _chain[0].Match(weight, italic, out substituted);
    }

    /// <summary>True when the face is a variable font, as read from its tables when it was added.</summary>
    /// <exception cref="ArgumentException">The face is not one of this collection.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public bool IsVariable(FontFace face)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(face);
        return _metadata.TryGetValue(face, out var metadata)
            ? metadata.IsVariable
            : throw new ArgumentException("The face does not belong to this font collection.", nameof(face));
    }

    /// <summary>Makes every later call fail. Called by the collection as it is disposed.</summary>
    internal void MarkDisposed() => _disposed = true;

    private static void ValidateWeight(int weight)
    {
        if (weight is < MinWeight or > MaxWeight)
        {
            throw new ArgumentOutOfRangeException(nameof(weight), weight, "The weight must be from 1 to 1000.");
        }
    }

    private void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(FontCollection));
        }
    }

    /// <summary>The faces of one family. There is at least one.</summary>
    private sealed class Family(RegisteredFace[] faces)
    {
        public FontFace Match(int weight, bool italic, out bool substituted)
        {
            var best = faces[0];
            for (var i = 1; i < faces.Length; i++)
            {
                if (IsBetter(faces[i].Metadata, best.Metadata, weight, italic))
                {
                    best = faces[i];
                }
            }

            substituted = best.Metadata.Italic != italic || best.Metadata.Weight != weight;
            return best.Face;
        }

        /// <summary>
        /// Whether a face suits the request better than the best so far: the same style first, then the smaller difference
        /// in weight, then the heavier. No two faces of a family have the same weight and style, so that is a full order.
        /// </summary>
        private static bool IsBetter(FontMetadata candidate, FontMetadata best, int weight, bool italic)
        {
            var candidateSameStyle = candidate.Italic == italic;
            var bestSameStyle = best.Italic == italic;
            if (candidateSameStyle != bestSameStyle)
            {
                return candidateSameStyle;
            }

            var candidateDistance = Math.Abs(candidate.Weight - weight);
            var bestDistance = Math.Abs(best.Weight - weight);
            return candidateDistance != bestDistance
                ? candidateDistance < bestDistance
                : candidate.Weight > best.Weight;
        }
    }
}
