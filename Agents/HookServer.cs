using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>An approval the agent is holding for. Exactly one answer counts; null leaves it to the terminal.</summary>
public sealed class PendingApproval(ApprovalAsk ask)
{
    private readonly TaskCompletionSource<bool?> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ApprovalAsk Ask { get; } = ask;
    public Task<bool?> Answer => answer.Task;
    public void Resolve(bool? allow) => answer.TrySetResult(allow);
}

/// <summary>
/// Receives hook events on the loopback address only. The secret in the path keeps other programs and web pages
/// from posing as an agent. Nothing but a click on the card can produce an "allow".
/// </summary>
public sealed class HookServer(HookBoard board, string token) : IDisposable
{
    public const int DefaultPort = 47831;
    private const int MaxBody = 8 * 1024 * 1024;

    private readonly CancellationTokenSource stop = new();
    private readonly List<PendingApproval> pending = [];
    private TcpListener? listener;

    /// <summary>How long an agent holds before its own prompt takes over. Hook commands wait slightly longer.</summary>
    public TimeSpan Hold { get; init; } = TimeSpan.FromSeconds(45);
    /// <summary>Codex shows its own prompt only after the hook is done, so it holds for less.</summary>
    public TimeSpan CodexHold { get; init; } = TimeSpan.FromSeconds(30);
    public bool ApprovalsEnabled { get; set; } = true;
    public int Port { get; private set; }

    /// <summary>Raised on a background thread after every accepted event.</summary>
    public event Action? Changed;
    public event Action<PendingApproval>? ApprovalOpened, ApprovalClosed;

    /// <returns>False when the port is taken; the app then goes on with logs alone.</returns>
    public bool Start(int port = DefaultPort)
    {
        try
        {
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
        }
        catch (SocketException) { listener = null; return false; }
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Accept(listener);
        return true;
    }

    private async Task Accept(TcpListener source)
    {
        while (!stop.IsCancellationRequested)
            try { _ = Serve(await source.AcceptTcpClientAsync(stop.Token)); }
            catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException) { if (stop.IsCancellationRequested) return; }
    }

    private async Task Serve(TcpClient client)
    {
        using (client)
            try
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                limit.CancelAfter(TimeSpan.FromSeconds(10));
                var stream = client.GetStream();
                var (status, agent, body) = await ReadRequest(stream, limit.Token);
                string reply = "";
                if (status == 200) reply = await Handle(agent, body, stream);
                byte[] payload = Encoding.UTF8.GetBytes(reply);
                string type = payload.Length > 0 ? "Content-Type: application/json\r\n" : "";
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} {(status == 200 ? "OK" : "Refused")}\r\n{type}Content-Length: {payload.Length}\r\nConnection: close\r\n\r\n"));
                await stream.WriteAsync(payload);
            }
            catch (Exception e) when (e is IOException or SocketException or OperationCanceledException or ObjectDisposedException or JsonException) { /* The agent carries on without an answer. */ }
    }

    private async Task<(int Status, AgentKind Agent, string Body)> ReadRequest(NetworkStream stream, CancellationToken cancel)
    {
        var data = new MemoryStream();
        var chunk = new byte[16384];
        int headEnd = -1;
        while (headEnd < 0)
        {
            int n = await stream.ReadAsync(chunk, cancel);
            if (n == 0 || data.Length > 65536) throw new IOException("Incomplete request.");
            data.Write(chunk, 0, n);
            headEnd = data.GetBuffer().AsSpan(0, (int)data.Length).IndexOf("\r\n\r\n"u8);
        }
        string[] head = Encoding.ASCII.GetString(data.GetBuffer(), 0, headEnd).Split("\r\n");
        string? Header(string name) => head.Skip(1).FirstOrDefault(h => h.StartsWith(name + ":", StringComparison.OrdinalIgnoreCase))?[(name.Length + 1)..].Trim();

        string[] request = head[0].Split(' ');
        AgentKind agent = default;
        // Only browsers send Origin, and no agent is a browser.
        bool known = request.Length == 3 && request[0] == "POST" && Header("Origin") is null && FindAgent(request[1], out agent);
        if (!known) return (403, default, "");
        if (!int.TryParse(Header("Content-Length"), out int length) || length is < 0 or > MaxBody) return (413, default, "");
        if (string.Equals(Header("Expect"), "100-continue", StringComparison.OrdinalIgnoreCase))
            await stream.WriteAsync("HTTP/1.1 100 Continue\r\n\r\n"u8.ToArray(), cancel);
        while (data.Length < headEnd + 4 + length)
        {
            int n = await stream.ReadAsync(chunk, cancel);
            if (n == 0) throw new IOException("Incomplete request.");
            data.Write(chunk, 0, n);
        }
        return (200, agent, Encoding.UTF8.GetString(data.GetBuffer(), headEnd + 4, length));
    }

    private bool FindAgent(string path, out AgentKind agent)
    {
        foreach (var kind in Enum.GetValues<AgentKind>())
            if (path == HookConfig.Address(token, kind)) { agent = kind; return true; }
        agent = default;
        return false;
    }

    private async Task<string> Handle(AgentKind source, string body, NetworkStream stream)
    {
        if (board.Handle(source, body, DateTime.UtcNow) is not { } result) return "";
        // The call finishing, or the turn moving on, means the question was answered in the terminal.
        string? call = result.Event is "PostToolUse" or "PostToolUseFailure" ? result.Call : null;
        if (call is not null || result.Event is "Stop" or "UserPromptSubmit" or "SessionEnd") Release(result.Agent, result.SessionId, call);
        Changed?.Invoke();
        if (result.Ask is not { } ask || !ApprovalsEnabled || ApprovalOpened is null) return "";

        var approval = new PendingApproval(ask);
        lock (pending) pending.Add(approval);
        board.Hold(ask, true, false, DateTime.UtcNow);
        bool answered = false;
        try
        {
            ApprovalOpened.Invoke(approval);
            // The agent hangs up if the user answers there first or stops it.
            using var closed = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var hangUp = stream.ReadAsync(new byte[1], closed.Token).AsTask();
            await Task.WhenAny(approval.Answer, hangUp, Task.Delay(ask.Agent == AgentKind.Codex ? CodexHold : Hold, stop.Token));
            answered = approval.Answer.IsCompleted && approval.Answer.Result is not null || hangUp.IsCompleted;
            closed.Cancel();
            _ = hangUp.ContinueWith(t => t.Exception, TaskScheduler.Default);
            approval.Resolve(null);
            if (await approval.Answer is not { } allow) return "";
            object decision = allow ? new { behavior = "allow" } : new { behavior = "deny", message = "The user denied this in Agent Desk." };
            return JsonSerializer.Serialize(new { hookSpecificOutput = new { hookEventName = "PermissionRequest", decision } });
        }
        finally
        {
            lock (pending) pending.Remove(approval);
            board.Hold(ask, false, answered, DateTime.UtcNow);
            ApprovalClosed?.Invoke(approval);
            Changed?.Invoke();
        }
    }

    private void Release(AgentKind agent, string id, string? call)
    {
        lock (pending)
            foreach (var p in pending.Where(p => p.Ask.Agent == agent && p.Ask.SessionId == id && (call is null || p.Ask.Call == call))) p.Resolve(null);
    }

    public void Dispose()
    {
        lock (pending) foreach (var p in pending) p.Resolve(null);
        stop.Cancel();
        listener?.Stop();
    }
}
