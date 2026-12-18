using System.Runtime.InteropServices;
using HarfBuzzSharp;

namespace Toykhan.Hattat.Fonts;

/// <summary>
/// A private copy of a font file, pinned in memory for HarfBuzz to read, and shared by every face that is loaded from the file. A file that
/// lists several faces (a font collection) is copied once, however many faces it lists: each face makes its own HarfBuzz face over the one
/// blob, and the copy is released when the last of them lets go of it.
/// </summary>
/// <remarks>
/// <para>
/// The bytes are copied once, by <see cref="Copy"/>, and every check and every read after that works on the copy: the caller can reuse or
/// clear its array, and a change to it cannot slip in between a check and its use. The copy stays pinned as long as HarfBuzz may read it, and
/// it is HarfBuzz that says when that is over: the pin is released by the destroy callback of the native blob, which runs when the last
/// reference to the blob goes away. Those are the references of the HarfBuzz faces made over it, of the tables that they have read (a table
/// can outlive its face while a native call that uses it is running), and the one of this object. A file that is never disposed is covered
/// by the finalizers of the HarfBuzz objects, as the pin does not refer back to this object.
/// </para>
/// <para>
/// This object counts its holders: the code that made it (<see cref="Copy"/>, until <see cref="Dispose"/>) and each face that was loaded from it
/// (<see cref="FontFace.Load(FontFile, int)"/>, until the face is destroyed). When the last holder has gone it lets go of its own reference to
/// the blob, so that the memory is released then and not when the garbage collector gets to it. The faces of a file are loaded one after
/// another, by the code that holds the file.
/// </para>
/// </remarks>
internal sealed class FontFile : IDisposable
{
    private readonly byte[] _bytes;
    private readonly Pin? _pin;
    private readonly Blob? _blob;
    private int _holders = 1; // the code that made the file
    private int _disposed;

    private FontFile(byte[] bytes)
    {
        _bytes = bytes;
        if (bytes.Length == 0)
        {
            return; // HarfBuzz makes no blob of no bytes, and a file of none is no font: FontFace.Load refuses it before it needs a blob
        }

        _pin = new Pin(bytes);
        try
        {
            // The callback is the pin's own, not a closure over this object: it must not keep this object (and the blob, which it refers
            // to) alive, or a face that is never disposed would never be finalized and its bytes would stay pinned for good.
            _blob = new Blob(_pin.Address, bytes.Length, MemoryMode.ReadOnly, _pin.Free);
        }
        catch
        {
            _pin.Free();
            throw;
        }
    }

    /// <summary>The bytes of the file: the private copy. It is an ordinary array, so it can be read after the file has been released.</summary>
    public ReadOnlyMemory<byte> Data => _bytes;

    /// <summary>
    /// Whether the copy is still held in place for HarfBuzz. It is not once the last native reference to the blob has gone, which is when the last
    /// holder has let go (if HarfBuzz uses nothing of it any longer). For tests, which show that the memory of a file is released and not before it is time.
    /// </summary>
    internal bool IsPinned => _pin?.IsPinned ?? false;

    /// <summary>The native blob over the copy. It is valid while the caller holds the file.</summary>
    internal Blob Blob => _blob ?? throw new InvalidOperationException("The font file has no bytes.");

    /// <summary>Makes a file of a copy of the bytes. The caller is its first holder and disposes it when it has loaded the faces that it needs.</summary>
    public static FontFile Copy(ReadOnlyMemory<byte> data) => new(data.ToArray());

    /// <summary>Takes a hold on the file for a face that is loaded from it. <see cref="Release"/> gives it back.</summary>
    /// <exception cref="ObjectDisposedException">The file has no holder left: its copy has been released.</exception>
    internal void Retain()
    {
        int holders;
        do
        {
            holders = Volatile.Read(ref _holders);
            if (holders <= 0)
            {
                throw new ObjectDisposedException(nameof(FontFile));
            }
        }
        while (Interlocked.CompareExchange(ref _holders, holders + 1, holders) != holders);
    }

    /// <summary>Gives back a hold that <see cref="Retain"/> took. The last one lets go of the blob.</summary>
    internal void Release()
    {
        var holders = Interlocked.Decrement(ref _holders);
        if (holders < 0)
        {
            throw new InvalidOperationException("The font file was released more often than it was held.");
        }

        if (holders == 0)
        {
            _blob?.Dispose();
        }
    }

    /// <summary>Gives back the hold of the code that made the file. May be called more than once.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Release();
        }
    }

    /// <summary>
    /// A pinned array. It is freed once, by whoever comes first: the destroy callback of the blob (which can run on any thread, and when the
    /// blob is never disposed, on the finalizer thread) or the constructor that failed to make the blob.
    /// </summary>
    private sealed class Pin
    {
        private GCHandle _handle;
        private int _freed;

        public Pin(byte[] bytes)
        {
            _handle = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            Address = _handle.AddrOfPinnedObject();
        }

        public IntPtr Address { get; }

        public bool IsPinned => Volatile.Read(ref _freed) == 0;

        public void Free()
        {
            if (Interlocked.Exchange(ref _freed, 1) == 0)
            {
                _handle.Free();
            }
        }
    }
}
