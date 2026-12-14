using System.Runtime.ExceptionServices;

namespace Toykhan.Hattat.Skia;

/// <summary>
/// The memory that the PDF writer of Skia writes the file to. Skia calls <see cref="Write(byte[], int, int)"/> from native code, where an exception that is not
/// caught ends the process, so the buffer does not let one out: the first failure (a file that does not fit in memory is the one that can happen) is kept,
/// what Skia writes after it is not taken, and <see cref="ThrowIfFailed"/> gives the failure to managed code when the writer is done with Skia.
/// </summary>
/// <remarks>
/// The stream of the caller is never given to Skia for the same reason: it is any <see cref="Stream"/>, and the exceptions that it throws (a position
/// that it does not have, a write that fails) would go through native frames. The bytes of the file are copied to it by managed code.
/// </remarks>
internal sealed class SkiaPdfBuffer : MemoryStream
{
    private readonly Action? _beforeWrite;
    private ExceptionDispatchInfo? _failure;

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

    /// <summary>The bytes from <paramref name="from"/> to the end, which is what has been written since the first <paramref name="from"/> bytes were taken. The memory is the buffer's own and is valid until the next write.</summary>
    public ReadOnlyMemory<byte> Since(int from)
    {
        if (!TryGetBuffer(out var buffer))
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        return new ReadOnlyMemory<byte>(buffer.Array, buffer.Offset + from, buffer.Count - from);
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
