using System.Buffers.Binary;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text;

namespace Toykhan.Hattat.Tests.Support;

/// <summary>What a dump of the process holds; the numbers are those of the diagnostic protocol of the runtime.</summary>
internal enum DumpKind
{
    /// <summary>The stacks and the modules, without the heap.</summary>
    Normal = 1,

    /// <summary>As <see cref="Normal"/>, with the memory of the managed heap.</summary>
    WithHeap = 2,

    /// <summary>The least that tells what the threads were doing.</summary>
    Triage = 3,

    /// <summary>All the memory of the process.</summary>
    Full = 4,
}

/// <summary>
/// A dump of the test process itself, asked of the runtime through its diagnostic endpoint: the runtime then runs its own createdump, which is also
/// why this works where Linux does not let a child process dump its parent (ptrace restrictions).
/// </summary>
/// <remarks>
/// <para>
/// The protocol is that of https://github.com/dotnet/diagnostics/blob/main/documentation/design-docs/ipc-protocol.md.
/// On Windows the endpoint is the named pipe <c>dotnet-diagnostic-{pid}</c>, elsewhere a Unix domain socket file
/// <c>dotnet-diagnostic-{pid}-{key}-socket</c> in the temporary folder (the one that TMPDIR names, as the runtime reads it). A request is a header of
/// 20 bytes (the magic <c>DOTNET_IPC_V1</c> and a 0 byte, the size of the whole message, the command set, the command id and two reserved bytes) and
/// a payload; all numbers are little-endian.
/// </para>
/// <para>
/// The exchange is done on a thread of its own, with calls that block, and not on the thread pool: this is used when a call did not end, and the
/// pool may be what is wrong.
/// </para>
/// </remarks>
internal static class ProcessDump
{
    private const int HeaderSize = 20;
    private const byte DumpCommandSet = 0x01;
    private const byte GenerateCoreDump = 0x01;
    private const byte ServerCommandSet = 0xFF;
    private const byte OkCommand = 0x00;
    private const byte ErrorCommand = 0xFF;
    private static readonly byte[] Magic = [.. "DOTNET_IPC_V1"u8, (byte)0];

    /// <summary>
    /// Asks the runtime of this process to write a dump to <paramref name="path"/> (a folder that is not there is made).
    /// Returns true when the runtime answered that it was done and the file is there and not empty. It throws for none of: an I/O, socket,
    /// pipe, protocol or timeout failure, a runtime that has no diagnostic endpoint; it returns false and says why in <paramref name="failure"/>.
    /// </summary>
    /// <param name="path">Where the dump is written.</param>
    /// <param name="kind">What the dump holds.</param>
    /// <param name="limit">How long to wait for the runtime to answer, the dump included.</param>
    /// <param name="failure">Empty when true, otherwise the reason in plain words.</param>
    public static bool TryWrite(string path, DumpKind kind, TimeSpan limit, out string failure)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var folder = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
            }

            string? outcome = null;
            var thread = new Thread(() => outcome = Exchange(full, kind, limit)) { IsBackground = true, Name = "Process dump" };
            thread.Start();
            if (!thread.Join(limit + TimeSpan.FromSeconds(5)))
            {
                failure = $"no answer within {limit.TotalSeconds:F0} s";
                return false;
            }

            if (outcome is not null)
            {
                failure = outcome;
                return false;
            }

            if (!File.Exists(full) || new FileInfo(full).Length == 0)
            {
                failure = $"the runtime answered that the dump was written, but {full} is missing or empty";
                return false;
            }

            failure = "";
            return true;
        }
        catch (Exception ex)
        {
            failure = ex.Message;
            return false;
        }
    }

    // Returns null when the runtime answered OK, otherwise the reason.
    private static string? Exchange(string full, DumpKind kind, TimeSpan limit)
    {
        try
        {
            using var stream = Connect(limit, out var missing);
            if (stream is null)
            {
                return missing;
            }

            var request = Request(full, kind);
            stream.Write(request, 0, request.Length);
            stream.Flush();

            var header = new byte[HeaderSize];
            ReadFully(stream, header);
            if (!header.AsSpan(0, Magic.Length).SequenceEqual(Magic))
            {
                return "an answer that is not one of the protocol";
            }

            var size = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(14, 2));
            if (size < HeaderSize)
            {
                return "an answer that is not one of the protocol";
            }

            var payload = new byte[size - HeaderSize];
            ReadFully(stream, payload);
            var set = header[16];
            var id = header[17];
            var hresult = payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(payload) : 0;
            if (set == ServerCommandSet && id == OkCommand)
            {
                return hresult == 0 ? null : $"the runtime answered 0x{hresult:X8}";
            }

            if (set == ServerCommandSet && id == ErrorCommand)
            {
                return $"the runtime answered 0x{hresult:X8}";
            }

            return "an answer that is not one of the protocol";
        }
        catch (Exception ex)
        {
            return ex.Message;
        }
    }

    private static Stream? Connect(TimeSpan limit, out string? missing)
    {
        var pid = Environment.ProcessId;
        missing = null;
        if (OperatingSystem.IsWindows())
        {
            var pipe = new NamedPipeClientStream(".", $"dotnet-diagnostic-{pid}", PipeDirection.InOut);
            try
            {
                // With no pipe, Connect keeps retrying until its timeout, so it is not given the whole limit of the dump.
                pipe.Connect((int)Math.Min(limit.TotalMilliseconds, TimeSpan.FromSeconds(10).TotalMilliseconds));
            }
            catch (Exception ex) when (ex is TimeoutException or IOException)
            {
                pipe.Dispose();
                missing = $"the runtime has no diagnostic endpoint for process {pid} (pipe dotnet-diagnostic-{pid}): {ex.Message}";
                return null;
            }

            return pipe;
        }

        var temporary = Path.GetTempPath();
        var candidates = Directory.Exists(temporary) ? new DirectoryInfo(temporary).GetFiles($"dotnet-diagnostic-{pid}-*-socket") : [];
        if (candidates.Length == 0)
        {
            missing = $"the runtime has no diagnostic endpoint for process {pid} in {temporary}";
            return null;
        }

        var latest = candidates.OrderByDescending(file => file.LastWriteTimeUtc).First();
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            socket.Connect(new UnixDomainSocketEndPoint(latest.FullName));
            var timeout = (int)Math.Min(limit.TotalMilliseconds, int.MaxValue);
            socket.ReceiveTimeout = timeout;
            socket.SendTimeout = timeout;
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        return new NetworkStream(socket, ownsSocket: true);
    }

    private static byte[] Request(string path, DumpKind kind)
    {
        var text = Encoding.Unicode.GetBytes(path);
        var message = new byte[HeaderSize + 4 + text.Length + 2 + 4 + 4];
        Magic.CopyTo(message, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(message.AsSpan(14, 2), (ushort)message.Length);
        message[16] = DumpCommandSet;
        message[17] = GenerateCoreDump;
        var at = HeaderSize;
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(at, 4), (uint)(path.Length + 1));
        at += 4;
        text.CopyTo(message, at);
        at += text.Length + 2;
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(at, 4), (uint)kind);
        at += 4;
        BinaryPrimitives.WriteUInt32LittleEndian(message.AsSpan(at, 4), 0u);
        return message;
    }

    private static void ReadFully(Stream stream, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var count = stream.Read(buffer, read, buffer.Length - read);
            if (count == 0)
            {
                throw new EndOfStreamException("the runtime closed the connection before it answered");
            }

            read += count;
        }
    }
}

/// <summary>
/// The dumps that calls which do not end take, at most one for each instance. The folder is named by the variable <see cref="FolderVariable"/>:
/// CI sets it to a folder that the upload of the files of a failed run takes, so that a call that is turned into a failure leaves a dump of the
/// process there. It is not set by default, and no dump is taken then. A dump is read with <c>dotnet-dump analyze</c> on the same kind of system
/// that it was taken on (a dump from Windows on Windows).
/// </summary>
internal sealed class HangDumps
{
    /// <summary>The name of the environment variable that names the folder of the dumps.</summary>
    public const string FolderVariable = "HATTAT_HANG_DUMPS";

    private readonly string? _folder;
    private readonly DumpKind _kind;
    private readonly TimeSpan _limit;
    private readonly object _gate = new();
    private string? _path;
    private string? _failure;
    private bool _done;

    /// <summary>Makes the dumps of one process: <paramref name="folder"/> is where the file is written (null or empty: none is taken).</summary>
    public HangDumps(string? folder, DumpKind kind, TimeSpan limit) => (_folder, _kind, _limit) = (folder, kind, limit);

    /// <summary>
    /// The dumps of the process: the folder is that of <see cref="FolderVariable"/>. Only a call that really does not end may take them, the one dump
    /// of the process being kept for it: a test that makes a call fail on purpose passes dumps of its own (a null folder, or a temporary one).
    /// </summary>
    public static HangDumps OfProcess { get; } = new(Environment.GetEnvironmentVariable(FolderVariable), DumpKind.WithHeap, TimeSpan.FromMinutes(3));

    /// <summary>
    /// How the pool of threads and the garbage collector stand, in one sentence: what a call that does not end may be waiting for.
    /// </summary>
    public static string PoolAndCollector() =>
        $"The pool had {ThreadPool.ThreadCount} threads and {ThreadPool.PendingWorkItemCount} queued work items; " +
        $"the garbage collector had paused the process for {GC.GetTotalPauseDuration().TotalSeconds:F1} s in all.";

    /// <summary>
    /// Takes the dump if none was taken yet, and returns one sentence for a failure message. Safe to call from several threads: one takes the dump
    /// and the others do not wait; they say at once that the dump is being taken, or was taken, there.
    /// </summary>
    /// <param name="what">Names the call that did not end; the file is named by the runtime and the process, so it is not used there.</param>
    public string Take(string what)
    {
        _ = what;
        if (string.IsNullOrEmpty(_folder))
        {
            return $"No dump was taken: {FolderVariable} is not set.";
        }

        bool first;
        string path;
        lock (_gate)
        {
            first = _path is null;
            _path ??= Path.GetFullPath(Path.Combine(_folder, $"hang-{Environment.Version}-{Environment.ProcessId}.dmp"));
            path = _path;
        }

        if (first)
        {
            var written = ProcessDump.TryWrite(path, _kind, _limit, out var failure);
            lock (_gate)
            {
                _failure = written ? null : failure;
                _done = true;
            }

            return written ? $"A dump of the process is at {path}." : $"No dump could be taken: {failure.TrimEnd('.')}.";
        }

        lock (_gate)
        {
            if (!_done)
            {
                return $"A dump is being taken at the first call that did not end ({path}).";
            }

            return _failure is null
                ? $"A dump was taken at the first call that did not end ({path})."
                : $"No dump could be taken at the first call that did not end: {_failure.TrimEnd('.')}.";
        }
    }
}
