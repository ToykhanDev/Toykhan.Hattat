namespace Toykhan.Hattat.Tests.Support;

/// <summary>
/// A stream that can be written and nothing else, as the body of a web response is: it cannot seek, has no length, and asks
/// for its position raises <see cref="NotSupportedException"/>. What is written is kept in memory.
/// </summary>
internal sealed class NonSeekableStream : Stream
{
    private readonly MemoryStream _written = new();

    public byte[] ToArray() => _written.ToArray();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => _written.Write(buffer, offset, count);

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
        _written.WriteAsync(buffer, cancellationToken);
}

/// <summary>A stream that takes <see cref="Limit"/> bytes and then fails every write with an <see cref="IOException"/>, as a full disk or a closed connection does.</summary>
internal sealed class FailingStream(int limit) : Stream
{
    private readonly MemoryStream _written = new();

    /// <summary>How many bytes are taken before the failures begin; a write that would go beyond it is not taken at all.</summary>
    public int Limit { get; } = limit;

    public int FailedWrites { get; private set; }

    public long Taken => _written.Length;

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _written.Length;

    public override long Position
    {
        get => _written.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Take(count, () => _written.Write(buffer, offset, count));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Take(buffer.Length, () => _written.Write(buffer.Span));
        return ValueTask.CompletedTask;
    }

    private void Take(int count, Action write)
    {
        if (_written.Length + count > Limit)
        {
            FailedWrites++;
            throw new IOException("The disk is full.");
        }

        write();
    }
}

/// <summary>
/// A stream whose asynchronous write does not finish at once and finishes on a thread of the pool, as the write of a network stream does: it does
/// not go back to the context of the caller (a stream library has no reason to). What the caller does after the write is then in the context of the
/// caller only if the caller asked for it.
/// </summary>
internal sealed class YieldingStream : Stream
{
    private readonly MemoryStream _written = new();

    public byte[] ToArray() => _written.ToArray();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _written.Length;

    public override long Position
    {
        get => _written.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => _written.Write(buffer, offset, count);

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var copy = buffer.ToArray();
        await Task.Run(() => _written.Write(copy), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// A stream whose asynchronous writes do not finish until the test opens the gate, so that what the caller does while a write is waiting is the
/// test's to do, and in a place of its own choosing: no sleeping and no race.
/// </summary>
internal sealed class GatedStream : Stream
{
    private readonly MemoryStream _written = new();
    private readonly TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public byte[] ToArray() => _written.ToArray();

    /// <summary>How many writes have begun (they may be waiting for the gate).</summary>
    public int WritesBegun { get; private set; }

    /// <summary>Lets the writes that wait, and all that come, finish.</summary>
    public void Open() => _gate.SetResult();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _written.Length;

    public override long Position
    {
        get => _written.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => _written.Write(buffer, offset, count);

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        WritesBegun++;
        await _gate.Task;
        _written.Write(buffer.Span);
    }
}

/// <summary>
/// A stream that keeps what is written to it and tells the test about each write when it is made: its size, in a list, and through a call that the
/// test may give (to look at the writer at the moment of the write). It can seek as little as the body of a web response.
/// </summary>
internal sealed class WatchedStream(Action<int>? onWrite = null) : Stream
{
    private readonly MemoryStream _written = new();

    /// <summary>The number of bytes of each write, in the order in which the writes were made.</summary>
    public List<int> Writes { get; } = [];

    public byte[] ToArray() => _written.ToArray();

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => _written.Length;

    public override long Position
    {
        get => _written.Position;
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Take(buffer.AsSpan(offset, count));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Take(buffer.Span);
        return ValueTask.CompletedTask;
    }

    private void Take(ReadOnlySpan<byte> bytes)
    {
        Writes.Add(bytes.Length);
        onWrite?.Invoke(bytes.Length);
        _written.Write(bytes);
    }
}

/// <summary>
/// A stream as the body of a response is in ASP.NET Core, where the server does not allow synchronous input and output unless it is told to: a
/// synchronous write, and a synchronous flush, throw an <see cref="InvalidOperationException"/>, and the asynchronous write works. It cannot seek, and has
/// no length.
/// </summary>
internal sealed class AsynchronousOnlyStream : Stream
{
    private readonly MemoryStream _written = new();

    public byte[] ToArray() => _written.ToArray();

    /// <summary>How many synchronous writes and flushes were tried, and refused.</summary>
    public int Refusals { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush() => Refuse();

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Refuse();

    public override void Write(ReadOnlySpan<byte> buffer) => Refuse();

    public override void WriteByte(byte value) => Refuse();

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        _written.Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    private void Refuse()
    {
        Refusals++;
        throw new InvalidOperationException("Synchronous operations are disallowed. Call WriteAsync or set AllowSynchronousIO to true instead.");
    }
}

/// <summary>An <see cref="IProgress{T}"/> that is called in the place of the call, as the plan of <c>SavePdfAsync</c> has it, and lets the test act on each value.</summary>
internal sealed class InlineProgress(Action<int>? onReport = null) : IProgress<int>
{
    private readonly List<int> _values = [];
    private readonly List<int> _threads = [];

    public IReadOnlyList<int> Values => _values;

    /// <summary>The managed thread that each value was reported on.</summary>
    public IReadOnlyList<int> Threads => _threads;

    public void Report(int value)
    {
        _values.Add(value);
        _threads.Add(Environment.CurrentManagedThreadId);
        onReport?.Invoke(value);
    }
}
