using System.Buffers.Binary;
using HarfBuzzSharp;

namespace Toykhan.Hattat.Fonts;

/// <summary>
/// One face of a font file supplied by the application. Shares a private, pinned copy of the bytes of the file with the other faces
/// of that file (<see cref="FontFile"/>) and owns the HarfBuzz objects built on it. Safe to read from several threads at once.
/// </summary>
internal sealed class FontFace : IDisposable
{
    private const uint TagTtcf = 0x74746366; // 'ttcf'
    private const uint TagOtto = 0x4F54544F; // 'OTTO'
    private const uint TagTrue = 0x74727565; // 'true'
    private const uint TagTrueType = 0x00010000;
    private const uint TagHead = 0x68656164;
    private const uint TagMaxp = 0x6D617870;
    private const uint TagGlyf = 0x676C7966;

    // The units-per-em range OpenType allows, and where the value sits in the 'head' table.
    private const int MinUnitsPerEm = 16;
    private const int MaxUnitsPerEm = 16384;
    private const int HeadUnitsPerEmOffset = 18;

    // What HarfBuzz requires of a 'head' table before it uses it: the whole version 1 layout, major version 1 and the
    // magic number. It treats any other 'head' table as an empty one (see ValidateHead).
    private const int HeadSize = 54;
    private const int HeadMagicNumberOffset = 12;
    private const uint HeadMagicNumber = 0x5F0F3CF5;

    private readonly object _gate = new();
    private readonly FontFile _file;
    private readonly Face _face;
    private readonly Font _font;
    private int _users;
    private bool _disposeRequested;

    private FontFace(FontFile file, Face face, Font font, int faceIndex, bool hasTrueTypeOutlines)
    {
        _file = file;
        _face = face;
        _font = font;
        FaceIndex = faceIndex;
        HasTrueTypeOutlines = hasTrueTypeOutlines;
        UnitsPerEm = face.UnitsPerEm;
        GlyphCount = face.GlyphCount;
    }

    /// <summary>
    /// The font file bytes this face was loaded from (a private copy). The other faces of the same file read the same array, so it is the
    /// whole file, with the data of every face in it.
    /// </summary>
    public ReadOnlyMemory<byte> Data => _file.Data;

    /// <summary>The file that this face was loaded from, with the copy of its bytes that the faces of the file share. For tests.</summary>
    internal FontFile Source => _file;

    public int FaceIndex { get; }

    public int UnitsPerEm { get; }

    public int GlyphCount { get; }

    /// <summary>True when the face has a 'glyf' table; false for CFF outlines.</summary>
    public bool HasTrueTypeOutlines { get; }

    /// <summary>For callers that own the face and do not dispose it concurrently. Library code uses <see cref="Acquire"/>.</summary>
    internal Face HbFace
    {
        get
        {
            ThrowIfDisposed();
            return _face;
        }
    }

    /// <summary>For callers that own the face and do not dispose it concurrently. Library code uses <see cref="Acquire"/>.</summary>
    internal Font HbFont
    {
        get
        {
            ThrowIfDisposed();
            return _font;
        }
    }

    /// <summary>
    /// Takes a lease on the native objects for the duration of a native call. While a lease is held,
    /// <see cref="Dispose"/> from another thread is deferred until the lease is returned.
    /// </summary>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    internal Lease Acquire()
    {
        lock (_gate)
        {
            if (_disposeRequested)
            {
                throw new ObjectDisposedException(nameof(FontFace));
            }

            _users++;
        }

        return new Lease(this);
    }

    /// <summary>
    /// Looks a code point up in the character map of the font: whether the face has a glyph for it, and which. Gives false,
    /// with <paramref name="glyph"/> 0, for a code point the face has no glyph for, including a value that is no code
    /// point (negative, above 0x10FFFF, or half of a surrogate pair). Takes a lease for the call: a disposal from
    /// another thread takes effect when the call returns, not before.
    /// </summary>
    /// <param name="codePoint">The code point to look up.</param>
    /// <param name="glyph">The glyph id when there is a glyph, else 0.</param>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    public bool TryGetGlyph(int codePoint, out uint glyph) => TryGetGlyph(codePoint, out glyph, beforeNativeCall: null);

    /// <summary>
    /// <see cref="TryGetGlyph(int, out uint)"/> with a call for tests: <paramref name="beforeNativeCall"/> is called with
    /// the lease once it is taken, just before the native objects are used. That is the moment at which a disposal from
    /// another thread must not take effect, so a test can dispose the face there and check that nothing is destroyed under
    /// the lookup, without depending on how threads happen to run.
    /// </summary>
    /// <param name="codePoint">The code point to look up.</param>
    /// <param name="glyph">The glyph id when there is a glyph, else 0.</param>
    /// <param name="beforeNativeCall">Called with the lease before the native call; not called for a value that is no code point.</param>
    /// <exception cref="ObjectDisposedException">The face has been disposed.</exception>
    internal bool TryGetGlyph(int codePoint, out uint glyph, Action<Lease>? beforeNativeCall)
    {
        using var lease = Acquire();
        if (codePoint is < 0 or > 0x10FFFF)
        {
            glyph = 0;
            return false;
        }

        beforeNativeCall?.Invoke(lease);
        return lease.HbFont.TryGetGlyph((uint)codePoint, out glyph);
    }

    /// <summary>
    /// Loads a face from a copy that is made of the bytes. Data that is not a usable font is rejected here, before any native shaping or
    /// drawing sees it. A file with several faces is better loaded with <see cref="Load(FontFile, int)"/>, which copies it once for all of
    /// them. Failures that are not about the font itself (the native library cannot be loaded, memory runs out) are not wrapped; see
    /// <see cref="IsPassThrough"/>.
    /// </summary>
    /// <exception cref="HattatFontException">The bytes are not a font, the font is damaged, or the face index is outside the file.</exception>
    public static FontFace Load(ReadOnlyMemory<byte> data, int faceIndex = 0)
    {
        // The caller's buffer is read once, here. The checks and everything after them work on the private copy,
        // so the caller can reuse or clear its array and a change to it cannot slip in between a check and its use.
        using var file = FontFile.Copy(data);
        return Load(file, faceIndex);
    }

    /// <summary>
    /// Loads a face of a file that has been copied: the face takes a hold on the file and shares its bytes with the other faces of the same
    /// file, and the file is released when the last of them has been disposed (and the code that made it has disposed it). Data that is not a
    /// usable font is rejected here, before any native shaping or drawing sees it. Failures that are not about the font itself (the native
    /// library cannot be loaded, memory runs out) are not wrapped; see <see cref="IsPassThrough"/>.
    /// </summary>
    /// <exception cref="HattatFontException">The bytes are not a font, the font is damaged, or the face index is outside the file.</exception>
    public static FontFace Load(FontFile file, int faceIndex)
    {
        ArgumentNullException.ThrowIfNull(file);
        var hasTrueTypeOutlines = ValidateDirectory(file.Data.Span, faceIndex, out var unitsPerEm);

        // The face's hold on the file is given back when the face is destroyed, or here when the load fails. The copy is pinned until
        // HarfBuzz lets go of the blob, which can be later than the disposal of the face (a subset in progress holds a reference).
        file.Retain();
        Face? face = null;
        Font? font = null;
        try
        {
            face = new Face(file.Blob, faceIndex);
            if (face.GlyphCount <= 0)
            {
                throw new HattatFontException("The font has no glyphs.");
            }

            // The 'head' table was checked in ValidateDirectory: HarfBuzz would hide a bad units-per-em value, or a
            // 'head' table it does not accept, behind 1000. It must also read the value that was checked, and it does
            // not where it cannot use the directory as it is: it finds a table by binary search, so in a directory not
            // sorted by tag it can miss 'head' and report 1000, and with two 'head' records it reads one of them,
            // while Skia (FreeType) reads the first. Text shaped at one value and drawn at the other would have every
            // glyph in the wrong place.
            if (face.UnitsPerEm != unitsPerEm)
            {
                throw new HattatFontException(
                    $"HarfBuzz reads units-per-em {face.UnitsPerEm} from the font, but its 'head' table says {unitsPerEm}. "
                    + "The table directory is probably not sorted by tag, or lists 'head' more than once.");
            }

            font = new Font(face);
            font.SetFunctionsOpenType();
            font.SetScale(face.UnitsPerEm, face.UnitsPerEm);
            return new FontFace(file, face, font, faceIndex, hasTrueTypeOutlines);
        }
        catch (Exception ex)
        {
            // Whatever the failure, the native objects and the hold on the file are released first; a filter on the catch
            // would run before this cleanup, so the decision is made after it.
            font?.Dispose();
            face?.Dispose();
            file.Release();

            if (IsPassThrough(ex))
            {
                throw;
            }

            throw new HattatFontException("The font could not be loaded.", ex);
        }
    }

    /// <summary>
    /// True for a failure while loading that is not about the font: the native library is missing or unusable, or
    /// memory has run out. Such a failure reaches the caller as it is, so that a broken installation is not reported
    /// as a damaged font. Any other failure inside the native calls is taken to be caused by the font and is wrapped.
    /// </summary>
    internal static bool IsPassThrough(Exception exception) =>
        exception is HattatFontException
            or DllNotFoundException
            or EntryPointNotFoundException
            or BadImageFormatException
            or TypeInitializationException
            or OutOfMemoryException;

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposeRequested)
            {
                return;
            }

            _disposeRequested = true;
            if (_users > 0)
            {
                return; // The last lease destroys the native objects.
            }
        }

        Destroy();
    }

    private void Release()
    {
        lock (_gate)
        {
            _users--;
            if (!_disposeRequested || _users > 0)
            {
                return;
            }
        }

        Destroy();
    }

    private void Destroy()
    {
        _font.Dispose();
        _face.Dispose();
        _file.Release(); // the copy of the file goes with the last face that was loaded from it
    }

    private void ThrowIfDisposed()
    {
        lock (_gate)
        {
            if (_disposeRequested)
            {
                throw new ObjectDisposedException(nameof(FontFace));
            }
        }
    }

    /// <summary>A hold on a face's native objects. Dispose it when the native call has returned.</summary>
    internal readonly struct Lease : IDisposable
    {
        private readonly FontFace _owner;

        internal Lease(FontFace owner) => _owner = owner;

        public Face HbFace => _owner._face;

        public Font HbFont => _owner._font;

        public void Dispose() => _owner.Release();
    }

    /// <summary>
    /// Reads the OpenType table directory of the requested face and checks that every table lies inside
    /// the data and that each 'head' table is one HarfBuzz accepts and holds a usable units-per-em value. HarfBuzz does
    /// not fail on bad data (it returns an empty face, ignores a 'head' table it does not accept, or replaces a
    /// units-per-em value it does not accept with 1000), so this is done up front.
    /// </summary>
    /// <param name="data">The font file.</param>
    /// <param name="faceIndex">The face to read the directory of.</param>
    /// <param name="unitsPerEm">The units-per-em value of the first 'head' record, which has been checked.</param>
    /// <returns>True when the face has a 'glyf' table.</returns>
    private static bool ValidateDirectory(ReadOnlySpan<byte> data, int faceIndex, out int unitsPerEm)
    {
        unitsPerEm = 0;
        if (data.Length < 12)
        {
            throw new HattatFontException("The data is too short to be a font.");
        }

        if (faceIndex < 0)
        {
            throw new HattatFontException($"Face index {faceIndex} is outside the font file.");
        }

        var signature = BinaryPrimitives.ReadUInt32BigEndian(data);
        long directory;
        if (signature == TagTtcf)
        {
            var faceCount = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
            if (faceIndex >= faceCount)
            {
                throw new HattatFontException($"Face index {faceIndex} is outside the font file ({faceCount} faces).");
            }

            long entry = 12 + (4L * faceIndex);
            if (entry + 4 > data.Length)
            {
                throw new HattatFontException("The font collection header is truncated.");
            }

            directory = BinaryPrimitives.ReadUInt32BigEndian(data[(int)entry..]);
        }
        else if (signature is TagTrueType or TagOtto or TagTrue)
        {
            if (faceIndex != 0)
            {
                throw new HattatFontException($"Face index {faceIndex} is outside the font file (1 face).");
            }

            directory = 0;
        }
        else
        {
            throw new HattatFontException("The data is not an OpenType or TrueType font.");
        }

        if (directory + 12 > data.Length)
        {
            throw new HattatFontException("The font table directory is truncated.");
        }

        var face = data[(int)directory..];
        var faceSignature = BinaryPrimitives.ReadUInt32BigEndian(face);
        if (faceSignature is not (TagTrueType or TagOtto or TagTrue))
        {
            throw new HattatFontException("The data is not an OpenType or TrueType font.");
        }

        int tableCount = BinaryPrimitives.ReadUInt16BigEndian(face[4..]);
        if (12 + (16L * tableCount) > face.Length)
        {
            throw new HattatFontException("The font table directory is truncated.");
        }

        bool hasHead = false, hasMaxp = false, hasGlyf = false;
        for (var i = 0; i < tableCount; i++)
        {
            var record = face.Slice(12 + (16 * i), 16);
            var tag = BinaryPrimitives.ReadUInt32BigEndian(record);
            long offset = BinaryPrimitives.ReadUInt32BigEndian(record[8..]);
            long length = BinaryPrimitives.ReadUInt32BigEndian(record[12..]);
            if (offset + length > data.Length)
            {
                throw new HattatFontException("The font is truncated: a table lies outside the data.");
            }

            if (tag == TagHead)
            {
                // Every 'head' record is checked, not only the first, so a duplicate cannot be the one HarfBuzz reads.
                // The first one gives the value HarfBuzz is expected to report, as it is the one Skia reads.
                var headUnitsPerEm = ValidateHead(data.Slice((int)offset, (int)length));
                if (!hasHead)
                {
                    unitsPerEm = headUnitsPerEm;
                }

                hasHead = true;
            }

            hasMaxp |= tag == TagMaxp;
            hasGlyf |= tag == TagGlyf;
        }

        if (!hasHead || !hasMaxp)
        {
            throw new HattatFontException("The font lacks a required table ('head' or 'maxp').");
        }

        return hasGlyf;
    }

    /// <summary>
    /// Checks a 'head' table the way HarfBuzz does before it uses one (the whole version 1 layout of 54 bytes, major
    /// version 1 and the magic number), then its units-per-em value, a big-endian unsigned 16-bit value. HarfBuzz treats
    /// a table that fails the first checks as an empty one, and the face then reports units-per-em 1000 with no error;
    /// it does the same for a units-per-em value outside the range checked here.
    /// </summary>
    /// <returns>The units-per-em value of the table.</returns>
    private static int ValidateHead(ReadOnlySpan<byte> head)
    {
        if (head.Length < HeadSize)
        {
            throw new HattatFontException("The font's 'head' table is truncated.");
        }

        var majorVersion = BinaryPrimitives.ReadUInt16BigEndian(head);
        if (majorVersion != 1)
        {
            throw new HattatFontException($"The font's 'head' table has major version {majorVersion}; only version 1 is supported.");
        }

        var magicNumber = BinaryPrimitives.ReadUInt32BigEndian(head[HeadMagicNumberOffset..]);
        if (magicNumber != HeadMagicNumber)
        {
            throw new HattatFontException($"The font's 'head' table has no valid magic number (it is 0x{magicNumber:X8}; it must be 0x{HeadMagicNumber:X8}).");
        }

        int unitsPerEm = BinaryPrimitives.ReadUInt16BigEndian(head[HeadUnitsPerEmOffset..]);
        if (unitsPerEm is < MinUnitsPerEm or > MaxUnitsPerEm)
        {
            throw new HattatFontException(
                $"The font has no valid units-per-em value (it is {unitsPerEm}; it must be from {MinUnitsPerEm} to {MaxUnitsPerEm}).");
        }

        return unitsPerEm;
    }
}
