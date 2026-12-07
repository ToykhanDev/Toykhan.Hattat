using System.Buffers.Binary;
using System.Runtime.InteropServices;
using HarfBuzzSharp;

namespace Toykhan.Hattat.Fonts;

/// <summary>
/// One face of a font file supplied by the application. Owns a private, pinned copy of the
/// bytes and the HarfBuzz objects built on it. Safe to read from several threads at once.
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

    private readonly byte[] _bytes;
    private GCHandle _pin;
    private readonly Blob _blob;
    private readonly Face _face;
    private readonly Font _font;
    private int _disposed;

    private FontFace(byte[] bytes, GCHandle pin, Blob blob, Face face, Font font, int faceIndex, bool hasTrueTypeOutlines)
    {
        _bytes = bytes;
        _pin = pin;
        _blob = blob;
        _face = face;
        _font = font;
        FaceIndex = faceIndex;
        HasTrueTypeOutlines = hasTrueTypeOutlines;
        UnitsPerEm = face.UnitsPerEm;
        GlyphCount = face.GlyphCount;
    }

    /// <summary>The font file bytes this face was loaded from (a private copy).</summary>
    public ReadOnlyMemory<byte> Data => _bytes;

    public int FaceIndex { get; }

    public int UnitsPerEm { get; }

    public int GlyphCount { get; }

    /// <summary>True when the face has a 'glyf' table; false for CFF outlines.</summary>
    public bool HasTrueTypeOutlines { get; }

    internal Face HbFace
    {
        get
        {
            ThrowIfDisposed();
            return _face;
        }
    }

    internal Font HbFont
    {
        get
        {
            ThrowIfDisposed();
            return _font;
        }
    }

    /// <summary>Loads a face. Data that is not a usable font is rejected here, before any native shaping or drawing sees it.</summary>
    /// <exception cref="HattatFontException">The bytes are not a font, the font is damaged, or the face index is outside the file.</exception>
    public static FontFace Load(ReadOnlyMemory<byte> data, int faceIndex = 0)
    {
        var hasTrueTypeOutlines = ValidateDirectory(data.Span, faceIndex);

        var bytes = data.ToArray();
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        Blob? blob = null;
        Face? face = null;
        Font? font = null;
        try
        {
            blob = new Blob(pin.AddrOfPinnedObject(), bytes.Length, MemoryMode.ReadOnly);
            face = new Face(blob, faceIndex);
            if (face.GlyphCount <= 0)
            {
                throw new HattatFontException("The font has no glyphs.");
            }

            if (face.UnitsPerEm <= 0)
            {
                throw new HattatFontException("The font has no valid units-per-em value.");
            }

            font = new Font(face);
            font.SetFunctionsOpenType();
            font.SetScale(face.UnitsPerEm, face.UnitsPerEm);
            return new FontFace(bytes, pin, blob, face, font, faceIndex, hasTrueTypeOutlines);
        }
        catch (Exception ex)
        {
            font?.Dispose();
            face?.Dispose();
            blob?.Dispose();
            pin.Free();
            if (ex is HattatFontException)
            {
                throw;
            }

            throw new HattatFontException("The font could not be loaded.", ex);
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _font.Dispose();
        _face.Dispose();
        _blob.Dispose();
        _pin.Free();
    }

    private void ThrowIfDisposed()
    {
        if (Volatile.Read(ref _disposed) != 0)
        {
            throw new ObjectDisposedException(nameof(FontFace));
        }
    }

    /// <summary>
    /// Reads the OpenType table directory of the requested face and checks that every table lies inside
    /// the data. HarfBuzz does not fail on bad data (it returns an empty face), so this is done up front.
    /// </summary>
    /// <returns>True when the face has a 'glyf' table.</returns>
    private static bool ValidateDirectory(ReadOnlySpan<byte> data, int faceIndex)
    {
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

            hasHead |= tag == TagHead;
            hasMaxp |= tag == TagMaxp;
            hasGlyf |= tag == TagGlyf;
        }

        if (!hasHead || !hasMaxp)
        {
            throw new HattatFontException("The font lacks a required table ('head' or 'maxp').");
        }

        return hasGlyf;
    }
}
