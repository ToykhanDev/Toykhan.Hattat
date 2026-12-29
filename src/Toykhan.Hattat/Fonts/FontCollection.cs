using System.Buffers.Binary;
using System.Collections.ObjectModel;
using Toykhan.Hattat.Fonts;

namespace Toykhan.Hattat;

/// <summary>
/// The fonts an application gives to the library, and the order in which other fonts are tried for a character that the
/// font asked for does not have (the fallback chain). The library never looks at the fonts of the system.
/// </summary>
/// <remarks>
/// <para>
/// <b>Registering fonts.</b> Fonts are added from bytes, a stream or a file (<see cref="Add(ReadOnlyMemory{byte})"/>,
/// <see cref="Add(Stream)"/>, <see cref="AddFile"/>). A file that holds several faces (a font collection, usually
/// <c>.ttc</c>) adds every one of them. Faces are told apart by family, weight and italic, which are read from the font:
/// the family name from its <c>name</c> table (the typographic family when it has one), the weight from its
/// <c>OS/2</c> table, the style from its <c>OS/2</c> and <c>head</c> tables. Family names are compared as ordinal text
/// without regard to case. When a face has the family, weight and italic of one that is registered already, it is
/// ignored and the first one stays. A variable font is registered as the single face of its default instance; no other
/// instance of it is chosen. Bold and italic are never made up: when the exact face is not registered, the nearest weight
/// (the heavier one when two are equally near) and the upright style are used, and the library reports it.
/// </para>
/// <para>
/// <b>Using the collection.</b> The collection is frozen when a text layout or a document first uses it: from then on
/// <c>Add</c> and <see cref="SetFallback"/> throw <see cref="InvalidOperationException"/>. Registering is not thread safe:
/// set the collection up on one thread, before it is used. After that, any number of threads can use it at the same time,
/// for example by laying out text in parallel.
/// </para>
/// <para>
/// <b>Memory.</b> The collection keeps a private copy of the bytes of each file that it is given, so the caller may reuse
/// its buffer at once. The faces of one file share that copy: a file of 20 MB with five faces takes 20 MB, and a file may
/// list at most 256 faces. The copy is kept as long as one of the faces of its file is registered; a face that is ignored
/// because its family, weight and italic are registered already takes no memory of its own, and a file that has no face
/// to register is not kept.
/// </para>
/// <para>
/// <b>Disposing.</b> <see cref="Dispose"/> releases the native font objects. A layout or document that is using a face at
/// that moment finishes the step it is in. After it, adding a font, <see cref="SetFallback"/>, laying out text with the
/// collection, putting a finished layout of it on a page, and drawing or saving a page or a document that has text throw
/// <see cref="ObjectDisposedException"/>; <see cref="Families"/> and <see cref="Fallback"/> can still be read.
/// </para>
/// </remarks>
public sealed class FontCollection : IDisposable
{
    /// <summary>
    /// The most faces one file may list. The count comes from the file, and each face has native objects of its own and a
    /// table directory to read (the bytes of the file are shared by its faces, see <see cref="FontFile"/>), so a file that
    /// claimed millions of faces would use all the memory and a long time. No font collection in common use comes near this.
    /// </summary>
    internal const int MaxFacesPerFile = 256;

    private const uint TagTtcf = 0x74746366; // 'ttcf'

    private static readonly ReadOnlyCollection<string> NoNames = new(Array.Empty<string>());

    // The state is changed under the lock, and only while the collection is open (not frozen and not disposed). The lists
    // are replaced as a whole, never changed, so a reader holds a snapshot that stays as it was.
    private readonly object _gate = new();
    private readonly List<RegisteredFace> _faces = [];
    private volatile ReadOnlyCollection<string> _families = NoNames;
    private volatile ReadOnlyCollection<string> _fallback = NoNames;
    private volatile FontMatcher? _matcher;
    private volatile bool _disposed;

    /// <summary>Creates a collection with no fonts and no fallback chain.</summary>
    public FontCollection()
    {
    }

    /// <summary>
    /// The families that are registered, in the order they were first registered, each once. A family is spelled as it was
    /// first registered. The list is a snapshot: it does not change when fonts are added later.
    /// </summary>
    public IReadOnlyList<string> Families => _families;

    /// <summary>
    /// The fallback chain set by <see cref="SetFallback"/>: the families that are tried, in this order, for a character that
    /// the requested family does not have. Empty until it is set. The names are spelled as the families are registered.
    /// </summary>
    public IReadOnlyList<string> Fallback => _fallback;

    /// <summary>
    /// The matcher of the collection. The first read freezes the collection: <c>Add</c> and <see cref="SetFallback"/> fail
    /// from then on. Text layout reads it once when it starts.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    internal FontMatcher Matcher
    {
        get
        {
            var matcher = _matcher;
            if (matcher is not null && !_disposed)
            {
                return matcher;
            }

            lock (_gate)
            {
                ThrowIfDisposed();
                return _matcher ??= new FontMatcher(_faces, _fallback);
            }
        }
    }

    /// <summary>
    /// Registers every face of the font file in <paramref name="stream"/>, which is read from its current position to the
    /// end. The stream is not closed: the caller disposes it when it no longer needs it.
    /// The first face registered for a family, weight and italic is kept; a later one is ignored.
    /// </summary>
    /// <param name="stream">A readable stream of a font file (TrueType or OpenType, or a font collection).</param>
    /// <returns>
    /// The names of the families that this call registered, each once, in the order of the faces; a face that was ignored
    /// because its family, weight and italic were registered already adds no name.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException">The stream cannot be read.</exception>
    /// <exception cref="HattatFontException">The data is not a usable font. Nothing is registered then.</exception>
    /// <exception cref="InvalidOperationException">The collection is in use already.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public IReadOnlyList<string> Add(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(stream));
        }

        ThrowIfNotOpen(); // before reading, which may take long
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Add(new ReadOnlyMemory<byte>(buffer.GetBuffer(), 0, (int)buffer.Length));
    }

    /// <summary>
    /// Registers every face of a font file. The bytes are copied, so the caller may reuse its buffer.
    /// The first face registered for a family, weight and italic is kept; a later one is ignored.
    /// </summary>
    /// <param name="data">The bytes of a font file (TrueType or OpenType, or a font collection).</param>
    /// <returns>
    /// The names of the families that this call registered, each once, in the order of the faces; a face that was ignored
    /// because its family, weight and italic were registered already adds no name.
    /// </returns>
    /// <exception cref="HattatFontException">The data is not a usable font. Nothing is registered then.</exception>
    /// <exception cref="InvalidOperationException">The collection is in use already.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public IReadOnlyList<string> Add(ReadOnlyMemory<byte> data)
    {
        lock (_gate)
        {
            ThrowIfNotOpen();
            var faces = new List<FontFace>();
            var metadata = LoadFaces(data, faces);
            return Register(faces, metadata);
        }
    }

    /// <summary>
    /// Registers every face of a font file. The first face registered for a family, weight and italic is kept; a later one is ignored.
    /// </summary>
    /// <param name="path">The path of a font file (TrueType or OpenType, or a font collection).</param>
    /// <returns>
    /// The names of the families that this call registered, each once, in the order of the faces; a face that was ignored
    /// because its family, weight and italic were registered already adds no name.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty.</exception>
    /// <exception cref="IOException">The file cannot be read (for example <see cref="FileNotFoundException"/>).</exception>
    /// <exception cref="HattatFontException">The file is not a usable font. Nothing is registered then.</exception>
    /// <exception cref="InvalidOperationException">The collection is in use already.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public IReadOnlyList<string> AddFile(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        ThrowIfNotOpen(); // before reading
        return Add(File.ReadAllBytes(path));
    }

    /// <summary>
    /// Sets the fallback chain: the families that are tried, in this order, for a character that the requested family has
    /// no glyph for. The chain replaces the one that was set before; no families clears it. A family that is listed twice
    /// counts once.
    /// </summary>
    /// <param name="families">Names of registered families; case does not matter.</param>
    /// <exception cref="ArgumentNullException"><paramref name="families"/> is null.</exception>
    /// <exception cref="ArgumentException">A name is null, or is not the name of a registered family. The chain is not changed then.</exception>
    /// <exception cref="InvalidOperationException">The collection is in use already.</exception>
    /// <exception cref="ObjectDisposedException">The collection has been disposed.</exception>
    public void SetFallback(params string[] families)
    {
        ArgumentNullException.ThrowIfNull(families);
        lock (_gate)
        {
            ThrowIfNotOpen();
            var chain = new List<string>(families.Length);
            foreach (var family in families)
            {
                if (family is null)
                {
                    throw new ArgumentException("The list of families has a null entry.", nameof(families));
                }

                var registered = FindFamily(_families, family)
                    ?? throw new ArgumentException(
                        $"No font of the family '{MessageText.Name(family)}' is registered, so it cannot be used as a fallback. "
                        + "Add a font of that family first.",
                        nameof(families));
                if (FindFamily(chain, registered) is null)
                {
                    chain.Add(registered);
                }
            }

            _fallback = new ReadOnlyCollection<string>(chain);
        }
    }

    /// <summary>
    /// Releases the native font objects. A face that is being used by another thread at that moment is released when that
    /// use ends. After it, adding a font, <see cref="SetFallback"/>, laying out text with the collection, putting a finished
    /// layout of it on a page, and drawing or saving a page or a document that has text throw <see cref="ObjectDisposedException"/>;
    /// <see cref="Families"/> and <see cref="Fallback"/> can still be read. May be called more than once.
    /// </summary>
    public void Dispose()
    {
        RegisteredFace[] faces;
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _matcher?.MarkDisposed();
            faces = _faces.ToArray();
            _faces.Clear();
        }

        foreach (var registered in faces)
        {
            registered.Face.Dispose();
        }
    }

    private static string? FindFamily(IEnumerable<string> families, string name) =>
        families.FirstOrDefault(family => string.Equals(family, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The number of faces the file holds: the count in the header of a font collection, else one.</summary>
    private static int CountFaces(ReadOnlySpan<byte> data)
    {
        if (data.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(data) != TagTtcf)
        {
            return 1; // one face, or no font at all, which FontFace.Load tells
        }

        var count = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        if (count == 0)
        {
            throw new HattatFontException("The font collection lists no faces.");
        }

        if (count > MaxFacesPerFile)
        {
            throw new HattatFontException($"The font collection lists {count} faces; at most {MaxFacesPerFile} are supported.");
        }

        if (12L + (4L * count) > data.Length)
        {
            throw new HattatFontException("The font collection header is truncated.");
        }

        return (int)count;
    }

    /// <summary>
    /// Loads every face of the file into <paramref name="faces"/> and reads the metadata of each. The file is copied once, for all of its
    /// faces. Either all of it works or nothing is kept: when anything fails, every face that was loaded is released (it stays in
    /// <paramref name="faces"/>, which the caller drops with the exception), and the copy of the file with the last of them.
    /// </summary>
    /// <returns>The metadata of the faces, in the order of <paramref name="faces"/>.</returns>
    internal static FontMetadata[] LoadFaces(ReadOnlyMemory<byte> data, List<FontFace> faces)
    {
        try
        {
            var count = CountFaces(data.Span);

            // The faces hold the copy; this holds it while they are loaded, and lets go when they are, so that a file none of whose faces
            // is kept (all of them are ignored) is released as soon as the faces are.
            using var file = FontFile.Copy(data);
            for (var index = 0; index < count; index++)
            {
                faces.Add(FontFace.Load(file, index));
            }

            return faces.Select(FontMetadataReader.Read).ToArray();
        }
        catch
        {
            foreach (var face in faces)
            {
                face.Dispose();
            }

            throw;
        }
    }

    /// <summary>Adds the loaded faces, except those whose family, weight and italic are taken. Called under the lock.</summary>
    /// <returns>The families the registered faces belong to, each once.</returns>
    private ReadOnlyCollection<string> Register(List<FontFace> faces, FontMetadata[] metadata)
    {
        var families = new List<string>(_families);
        var added = new List<string>();
        for (var i = 0; i < faces.Count; i++)
        {
            var candidate = new RegisteredFace(faces[i], metadata[i]);
            if (_faces.Exists(registered => Same(registered.Metadata, candidate.Metadata)))
            {
                candidate.Face.Dispose(); // the face that was registered first stays
                continue;
            }

            var name = FindFamily(families, candidate.Metadata.Family);
            if (name is null)
            {
                name = candidate.Metadata.Family;
                families.Add(name);
            }

            if (FindFamily(added, name) is null)
            {
                added.Add(name);
            }

            _faces.Add(candidate);
        }

        _families = new ReadOnlyCollection<string>(families);
        return new ReadOnlyCollection<string>(added);
    }

    private static bool Same(FontMetadata first, FontMetadata second) =>
        first.Weight == second.Weight
        && first.Italic == second.Italic
        && string.Equals(first.Family, second.Family, StringComparison.OrdinalIgnoreCase);

    internal void ThrowIfDisposed()
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(FontCollection));
        }
    }

    /// <summary>Fails when the collection can no longer be changed: it is disposed, or it has been used (and is frozen).</summary>
    private void ThrowIfNotOpen()
    {
        ThrowIfDisposed();
        if (_matcher is not null)
        {
            throw new InvalidOperationException(
                "The font collection is already in use for laying out text, so fonts can no longer be added and the fallback chain "
                + "can no longer be changed. Set the collection up before its first use.");
        }
    }
}
