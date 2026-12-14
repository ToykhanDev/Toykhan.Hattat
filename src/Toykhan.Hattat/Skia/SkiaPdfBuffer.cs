using System.Runtime.ExceptionServices;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// The memory that the PDF writer of Skia writes the file to. Skia calls <see cref="Write(byte[], int, int)"/> from native code, where an exception that is not
/// caught ends the process, so the buffer does not let one out: the first failure (a file that does not fit in memory is the one that can happen) is kept,
/// what Skia writes after it is not taken, and <see cref="ThrowIfFailed"/> gives the failure to managed code when the writer is done with Skia.
/// </summary>
/// <remarks>
/// <para>
/// The stream of the caller is never given to Skia for the same reason: it is any <see cref="Stream"/>, and the exceptions that it throws (a position
/// that it does not have, a write that fails) would go through native frames. The bytes of the file are copied to it by managed code.
/// </para>
/// <para>
/// <b>What is held.</b> A buffer holds what Skia has written until it is told that it has been taken (<see cref="Release"/>): the writer that makes the whole
/// file before it writes anything never says so and the buffer has the whole file, and the writer that goes page by page copies <see cref="Pending"/> to the
/// stream after each page and then lets it go, so that the buffer holds one page and not all of them. <see cref="Stream.Length"/> and the array of the
/// buffer are what is held. <see cref="Position"/> is where in the file Skia is, as it asks (it asks for nothing else of the stream: the table of the file
/// holds the places of its objects), so it counts what was let go too.
/// </para>
/// </remarks>
internal sealed class SkiaPdfBuffer : MemoryStream
{
    private readonly Action? _beforeWrite;
    private ExceptionDispatchInfo? _failure;
    private long _released;

    /// <summary>Makes a buffer that takes everything that is written to it.</summary>
    public SkiaPdfBuffer()
        : this(beforeWrite: null)
    {
    }

    /// <summary>
    /// The same, and <paramref name="beforeWrite"/> is called before each write that is taken, and may throw: that is the failure of a write (for tests).
    /// </summary>
    internal SkiaPdfBuffer(Action? beforeWrite) => _beforeWrite = beforeWrite;

    /// <summary>Throws the failure of the first write that could not be taken, if there was one.</summary>
    public void ThrowIfFailed() => _failure?.Throw();

    /// <summary>
    /// Where in the file Skia is: the number of bytes that it has written in all, those that are held and those that were let go. It is the place of the
    /// next byte, and the only thing that Skia asks of the stream. It is not set: the file is written from its first byte to its last, so a move of the
    /// position is a failure, which is kept like that of a write (it is not thrown, as it could be asked from native code) and is given by
    /// <see cref="ThrowIfFailed"/>; the position stays where it is.
    /// </summary>
    public override long Position
    {
        get => _released + base.Position;
        set => _failure ??= ExceptionDispatchInfo.Capture(new NotSupportedException("The file is written from its first byte to its last: the position of the buffer is not moved."));
    }

    /// <summary>
    /// What Skia has written and has not been let go: the bytes that are held. The memory is the buffer's own, and is valid until the next write or the
    /// next <see cref="Release"/>.
    /// </summary>
    public ReadOnlyMemory<byte> Pending => TryGetBuffer(out var segment) ? segment.AsMemory() : ReadOnlyMemory<byte>.Empty;

    /// <summary>
    /// Lets go of the bytes that are held, which have been taken (written to the stream of the caller): the buffer keeps nothing of them, and
    /// <see cref="Position"/> goes on from where it was. What Skia writes next is held from the start of the memory that is kept for the buffer.
    /// </summary>
    public void Release()
    {
        _released += base.Length;
        SetLength(0);
    }

    public override void Write(byte[] buffer, int offset, int count)
    {
        if (_failure is not null)
        {
            return;
        }

        try
        {
            _beforeWrite?.Invoke();
            base.Write(buffer, offset, count);
        }
        catch (Exception ex)
        {
            _failure = ExceptionDispatchInfo.Capture(ex);
        }
    }

    // Skia writes arrays. The other kinds of write that a stream has come to the one above (the write of a span of a class that is derived from
    // MemoryStream would come to it too, and ask the hook twice), so that each keeps a failure to itself and the hook is asked once for each write.
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var array = buffer.ToArray();
        Write(array, 0, array.Length);
    }

    public override void WriteByte(byte value) => Write([value], 0, 1);
}
