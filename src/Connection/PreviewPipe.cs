// Modified for Forma Closet from Forma (Apache-2.0).
using System.IO.Pipes;
using System.Text;

namespace FormaCloset.Connection;

/// <summary>One local client, one UTF-8 line, one frame-thread callback. The listener never accesses game services.</summary>
internal sealed class PreviewPipe : IDisposable
{
    private const int RequestLimit = 16_384, ReplyLimit = 1536 * 1024, TimeoutMs = 3000;
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static string Error(string code) => "{\"ok\":false,\"error\":\"" + code + "\"}";

    private sealed class Request(string line, Task<int> disconnected)
    {
        internal readonly string Line = line;
        internal readonly Task<int> Disconnected = disconnected;
        internal readonly long Deadline = Environment.TickCount64 + TimeoutMs;
        internal readonly TaskCompletionSource<string> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly CancellationTokenSource _stop = new();
    private readonly Task _listener = Task.CompletedTask;
    private Request? _pending;
    private int _disposed;
    private volatile bool _failed;
    internal bool Failed => _failed;

    internal PreviewPipe(string name = "FormaCloset.Stylist.v1")
    {
        if (!OperatingSystem.IsWindows()) { _failed = true; return; }
        try
        {
            var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, 4096, 4096);
            _listener = Listen(server, _stop.Token);
        }
        catch (Exception) { _failed = true; }
    }

    internal void Pump(Func<string, Task<string>> handler) => Pump((line,_) => handler(line));

    internal void Pump(Func<string, Task, Task<string>> handler)
    {
        var next = Interlocked.Exchange(ref _pending, null);
        if (next == null || Volatile.Read(ref _disposed) != 0 || next.Disconnected.IsCompleted ||
            Environment.TickCount64 >= next.Deadline) return;
        try { _ = Complete(next, handler(next.Line,next.Disconnected)); }
        catch (Exception) { next.Reply.TrySetResult(Error("handler_failed")); }
    }

    private static async Task Complete(Request request, Task<string> response)
    {
        try { request.Reply.TrySetResult(await response.ConfigureAwait(false)); }
        catch (Exception) { request.Reply.TrySetResult(Error("handler_failed")); }
    }

    private async Task Listen(NamedPipeServerStream server, CancellationToken stop)
    {
        try
        {
            var buffer = new byte[RequestLimit + 1]; // includes the terminating LF
            while (!stop.IsCancellationRequested)
            {
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                try { await Serve(server, buffer, stop).ConfigureAwait(false); }
                catch (IOException) { } // the client closed the connection
                catch (OperationCanceledException) { }
                if (!stop.IsCancellationRequested) server.Disconnect();
            }
        }
        catch (Exception) { if (!stop.IsCancellationRequested) _failed = true; }
        finally { server.Dispose(); }
    }

    private async Task Serve(NamedPipeServerStream server, byte[] buffer, CancellationToken stop)
    {
        string? line = null;
        string reply;
        using (var read = CancellationTokenSource.CreateLinkedTokenSource(stop))
        {
            read.CancelAfter(TimeoutMs);
            try
            {
                line = await ReadLine(server, buffer, read.Token).ConfigureAwait(false);
                if (line == null) return;
                reply = Error("bad_request");
            }
            catch (InvalidDataException) { reply = Error("bad_request"); }
            catch (DecoderFallbackException) { reply = Error("bad_utf8"); }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { reply = Error("read_timeout"); }
        }

        // A second line is never dispatched. Watching for EOF also invalidates a
        // request when its client disappears before the next game frame.
        using var io = CancellationTokenSource.CreateLinkedTokenSource(stop);
        var closed = server.ReadAsync(buffer.AsMemory(0, 1), io.Token).AsTask();
        try
        {
            if (line != null)
            {
                var request = new Request(line, closed);
                Volatile.Write(ref _pending, request);
                try
                {
                    var completed = await Task.WhenAny(request.Reply.Task, closed)
                        .WaitAsync(TimeSpan.FromMilliseconds(line.Contains("closet_view", StringComparison.Ordinal) ? 13500 : TimeoutMs), stop).ConfigureAwait(false);
                    if (completed == closed && await closed.ConfigureAwait(false) == 0) return;
                    if (completed == request.Reply.Task) reply = await request.Reply.Task.ConfigureAwait(false);
                }
                catch (TimeoutException) { reply = Error("dispatch_timeout"); }
                finally { Interlocked.CompareExchange(ref _pending, null, request); }
            }
            io.CancelAfter(TimeoutMs);
            await server.WriteAsync(EncodeReply(reply), io.Token).ConfigureAwait(false);
            // DisconnectNamedPipe discards unread bytes. Let the client read its
            // reply and close first, with the same bounded deadline as the write.
            int extra = await closed.ConfigureAwait(false);
            // An oversized or pipelined request can leave bytes after the
            // rejected frame. Allow its client to read the error before closing.
            if (extra != 0) await server.ReadAsync(buffer.AsMemory(), io.Token).ConfigureAwait(false);
        }
        finally
        {
            io.Cancel();
            if (!closed.IsCompletedSuccessfully)
            {
                try { await closed.ConfigureAwait(false); }
                catch (OperationCanceledException) { }
                catch (IOException) { }
            }
        }
    }

    private static async Task<string?> ReadLine(Stream stream, byte[] buffer, CancellationToken token)
    {
        int used = 0;
        while (used < buffer.Length)
        {
            int n = await stream.ReadAsync(buffer.AsMemory(used), token).ConfigureAwait(false);
            if (n == 0) return null;
            int end = Array.IndexOf(buffer, (byte)'\n', used, n);
            used += n;
            if (end < 0) continue;
            if (end != used - 1 || buffer.AsSpan(0, end).StartsWith(Encoding.UTF8.Preamble))
                throw new InvalidDataException();
            if (end > 0 && buffer[end - 1] == '\r') end--;
            if (end == 0 || Array.IndexOf(buffer, (byte)'\r', 0, end) >= 0) throw new InvalidDataException();
            return Utf8.GetString(buffer, 0, end);
        }
        throw new InvalidDataException();
    }

    private static byte[] EncodeReply(string? reply)
    {
        try
        {
            if (!string.IsNullOrEmpty(reply) && reply.Length < ReplyLimit && reply[0] != '\uFEFF' &&
                !reply.AsSpan().ContainsAny('\r', '\n') && Utf8.GetByteCount(reply) < ReplyLimit)
                return Utf8.GetBytes(reply + "\n");
        }
        catch (EncoderFallbackException) { }
        return Utf8.GetBytes(Error("bad_reply") + "\n");
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        _listener.GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
