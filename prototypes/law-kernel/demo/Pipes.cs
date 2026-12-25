using System.IO.Pipes;
using System.Text.Json;

namespace LawKernel.Demo;

internal sealed record Request(string Address, string? Key, string[] Claims, string Input, string[] Owes);

/// <summary>Named pipes between hosts on one machine. One request uses one connection.</summary>
internal sealed class PipeRemote(string scope) : IRemote
{
    public static string PipeName(string scope, string host) => $"ua-{scope}-{host}";

    public Reply Send(string host, string address, string? key, IReadOnlyCollection<string> claims, string input, IReadOnlyCollection<string> owes)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName(scope, host), PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            pipe.Connect(2000);
            using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(pipe, leaveOpen: true);
            writer.WriteLine(JsonSerializer.Serialize(new Request(address, key, [.. claims], input, [.. owes])));
            var line = reader.ReadLine() ?? throw new EndOfStreamException("The host closed the connection.");
            return JsonSerializer.Deserialize<Reply>(line)!;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            throw new HostUnreachableException(host, e);
        }
    }
}

internal static class PipeServer
{
    /// <summary>Serves requests until the token is cancelled. Accepted requests finish first.</summary>
    public static async Task Serve(Runtime runtime, string pipeName, CancellationToken stop)
    {
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            while (!stop.IsCancellationRequested)
            {
                using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try
                {
                    await pipe.WaitForConnectionAsync(stop);
                    using var reader = new StreamReader(pipe, leaveOpen: true);
                    if (await reader.ReadLineAsync(CancellationToken.None) is not { } line) continue;
                    var r = JsonSerializer.Deserialize<Request>(line)!;
                    Reply reply;
                    try { reply = runtime.Execute(r.Address, r.Claims, r.Input, r.Key, r.Owes); }
                    catch (LawViolationException e) { reply = new Reply(false, e.Message); } // The host must stay up.
                    await using var writer = new StreamWriter(pipe, leaveOpen: true) { AutoFlush = true };
                    await writer.WriteLineAsync(JsonSerializer.Serialize(reply));
                }
                catch (Exception e) when (e is IOException or OperationCanceledException) { /* The client left, or the host stops. */ }
            }
        }, CancellationToken.None)));
    }
}
