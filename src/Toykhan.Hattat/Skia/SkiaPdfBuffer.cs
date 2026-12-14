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
    private ExceptionDispatchInfo? _failure;

    /// <summary>Called before each write that is taken, and may throw: the failure of a write, for tests.</summary>
    public Action? BeforeWrite { get; set; }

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
            BeforeWrite?.Invoke();
            base.Write(buffer, offset, count);
        }
        catch (Exception ex)
        {
            _failure = ExceptionDispatchInfo.Capture(ex);
        }
    }

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (_failure is not null)
        {
            return;
        }

        try
        {
            BeforeWrite?.Invoke();
            base.Write(buffer);
        }
        catch (Exception ex)
        {
            _failure = ExceptionDispatchInfo.Capture(ex);
        }
    }

    public override void WriteByte(byte value)
    {
        if (_failure is not null)
        {
            return;
        }

        try
        {
            BeforeWrite?.Invoke();
            base.WriteByte(value);
        }
        catch (Exception ex)
        {
            _failure = ExceptionDispatchInfo.Capture(ex);
        }
    }
}
