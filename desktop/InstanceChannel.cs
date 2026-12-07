using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MDFileEditor;

internal sealed record LaunchBatch(Guid Id, string[] Paths, int Skipped)
{
    internal const int MaxFiles = 256;
    internal static LaunchBatch FromArguments(string[] args) =>
        new(Guid.NewGuid(), args.Take(MaxFiles).ToArray(), Math.Max(0, args.Length - MaxFiles));

    internal bool IsValid() => Id != Guid.Empty && Paths is { Length: <= MaxFiles } &&
        Skipped >= 0 && Skipped <= 32767 && Paths.All(path => path is { Length: > 0 and <= 32767 });
}

internal sealed class InstanceChannel : IDisposable
{
    private const int MaxPayload = 256 * 1024;
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private readonly string name;
    private readonly Mutex mutex;
    internal bool IsPrimary { get; }

    internal InstanceChannel()
    {
        using var identity = WindowsIdentity.GetCurrent();
        using var process = Process.GetCurrentProcess();
        name = $"MDFileEditor.v1.{process.SessionId}.{identity.User?.Value ?? throw new InvalidOperationException("No Windows user ID.")}";
        mutex = new Mutex(false, @"Local\" + name);
        try { IsPrimary = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { IsPrimary = true; }
    }

    internal async Task<bool> ForwardAsync(LaunchBatch request)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(request);
        if (payload.Length > MaxPayload)
            return false;
        var size = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(size, payload.Length);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (!deadline.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Options);
                await pipe.ConnectAsync(350, deadline.Token).ConfigureAwait(false);
                await pipe.WriteAsync(size, deadline.Token).ConfigureAwait(false);
                await pipe.WriteAsync(payload, deadline.Token).ConfigureAwait(false);
                var ack = new byte[1];
                await pipe.ReadExactlyAsync(ack, deadline.Token).ConfigureAwait(false);
                return ack[0] == 1;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                Trace.TraceWarning("Instance forwarding: {0}", ex.Message);
                try { await Task.Delay(100, deadline.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
            catch (OperationCanceledException) { break; }
            catch (UnauthorizedAccessException) { break; }
        }
        return false;
    }

    internal async Task ListenAsync(Func<LaunchBatch, Task<bool>> accept, CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, Options | PipeOptions.FirstPipeInstance);
                await pipe.WaitForConnectionAsync(stopping).ConfigureAwait(false);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stopping);
                deadline.CancelAfter(TimeSpan.FromSeconds(4));
                var token = deadline.Token;
                var size = new byte[sizeof(int)];
                await pipe.ReadExactlyAsync(size, token).ConfigureAwait(false);
                var length = BinaryPrimitives.ReadInt32LittleEndian(size);
                if (length is <= 0 or > MaxPayload)
                    continue;
                var payload = new byte[length];
                await pipe.ReadExactlyAsync(payload, token).ConfigureAwait(false);
                var request = JsonSerializer.Deserialize<LaunchBatch>(payload);
                var accepted = request?.IsValid() == true && await accept(request).WaitAsync(token).ConfigureAwait(false);
                await pipe.WriteAsync(new byte[] { accepted ? (byte)1 : (byte)0 }, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stopping.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Instance listener: {0}", ex.Message);
                try { await Task.Delay(100, stopping).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        }
    }

    public void Dispose()
    {
        if (IsPrimary)
            mutex.ReleaseMutex();
        mutex.Dispose();
    }
}
