using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>
/// Watches the AI servers that run on this PC: Ollama, which writes, and ComfyUI, which makes pictures and videos.
/// Only their status pages on 127.0.0.1 are read. Nothing is sent to a model, and prompts are never looked at.
/// </summary>
public sealed class LocalStudio(Func<DesktopState> look, Func<int, TimeSpan?> cpu, HttpMessageHandler? handler = null) : IDisposable
{
    private static readonly TimeSpan Often = TimeSpan.FromSeconds(1.5), Seldom = TimeSpan.FromSeconds(10);
    private const int MaxReply = 16 << 20;

    // No proxy: the address is always this PC.
    private readonly HttpClient client = new(handler ?? new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = MaxReply };
    private readonly CancellationTokenSource stop = new();
    private readonly OllamaReader ollama = new();
    private readonly ComfyReader comfy = new();
    private readonly object gate = new();
    private readonly Dictionary<AgentKind, SessionReading> readings = [];
    private int comfyPort = 8188;

    public bool WatchOllama { get; set; } = true;
    public bool WatchComfy { get; set; } = true;

    /// <summary>Raised on a background thread when one starts, stops or changes what it does.</summary>
    public event Action? Changed;

    public static bool Covers(AgentKind agent) => agent is AgentKind.Ollama or AgentKind.ComfyUI;

    /// <summary>null while the server is not running, or is not to be watched.</summary>
    public SessionReading? this[AgentKind agent]
    {
        get
        {
            if (!(agent == AgentKind.Ollama ? WatchOllama : WatchComfy)) return null;
            lock (gate) return readings.GetValueOrDefault(agent);
        }
    }

    public void Start()
    {
        _ = Run(AgentKind.Ollama, () => WatchOllama, AskOllama);
        _ = Run(AgentKind.ComfyUI, () => WatchComfy, AskComfy);
    }

    public void Dispose() => stop.Cancel();

    private async Task Run(AgentKind agent, Func<bool> wanted, Func<Task<SessionReading?>> ask)
    {
        int missed = 0;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                var found = wanted() ? await Task.Run(ask, stop.Token).ConfigureAwait(false) : null;
                // A server that is loading a large model can miss a question.
                missed = found is null ? missed + 1 : 0;
                if (found is not null || missed > 1) Set(agent, found);
                await Task.Delay(found is null && missed > 1 ? Seldom : Often, stop.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception e) { Debug.WriteLine(e); await Task.Delay(Seldom).ConfigureAwait(false); }
        }
    }

    private void Set(AgentKind agent, SessionReading? now)
    {
        bool news;
        lock (gate)
        {
            var before = readings.GetValueOrDefault(agent);
            news = before?.Phase != now?.Phase || before?.Detail != now?.Detail;
            if (now is null) readings.Remove(agent); else readings[agent] = now;
        }
        if (news) Changed?.Invoke();
    }

    public async Task<SessionReading?> AskOllama()
    {
        if (await Get(OllamaReader.Port(Environment.GetEnvironmentVariable("OLLAMA_HOST")), "/api/ps") is not { } page) return null;
        TimeSpan total = default;
        var runners = OllamaReader.Runners(look()).ToHashSet();
        foreach (int id in runners) total += cpu(id) ?? default;
        return ollama.Read(page, total, runners, DateTime.UtcNow);
    }

    public async Task<SessionReading?> AskComfy()
    {
        string? page = await Get(comfyPort, "/prompt");
        if (page is null && look().Processes.Values.Any(p => p.Name.StartsWith("ComfyUI", StringComparison.OrdinalIgnoreCase)))
        {
            // The desktop app uses its own port. Other programs like that one too, so it is only tried while the app is open.
            comfyPort = comfyPort == 8188 ? 8000 : 8188;
            page = await Get(comfyPort, "/prompt");
        }
        if (page is null) { comfyPort = 8188; return null; }
        if (ComfyReader.Remaining(page) is not { } left) return null;
        return comfy.Read(left > 0 ? await Get(comfyPort, "/queue") : null, left, DateTime.UtcNow);
    }

    private async Task<string?> Get(int port, string path)
    {
        try
        {
            using var reply = await client.GetAsync($"http://127.0.0.1:{port}{path}", stop.Token).ConfigureAwait(false);
            return reply.IsSuccessStatusCode ? await reply.Content.ReadAsStringAsync(stop.Token).ConfigureAwait(false) : null;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || e is OperationCanceledException && !stop.IsCancellationRequested) { return null; }
    }

    /// <summary>Processor time a process has used so far, or null when it has gone or belongs to someone else.</summary>
    public static TimeSpan? CpuTime(int id)
    {
        try { using var p = Process.GetProcessById(id); return p.TotalProcessorTime; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { return null; }
    }
}

/// <summary>Works out whether Ollama is writing. Its status page only lists the loaded models.</summary>
public sealed class OllamaReader
{
    /// <summary>Share of one processor core that a model's process needs while it writes, even on a graphics card.</summary>
    private const double BusyShare = 0.08;
    private static readonly TimeSpan Linger = TimeSpan.FromSeconds(3), SameMoment = TimeSpan.FromSeconds(0.5);

    private (DateTime At, TimeSpan Cpu, HashSet<int> Runners, Dictionary<string, DateTime> Ends)? last;
    private DateTime active = DateTime.MinValue;
    private DateTime? since;
    private bool worked;

    /// <summary>The port in OLLAMA_HOST, which may hold a host, a port, both or neither.</summary>
    public static int Port(string? host)
    {
        const int usual = 11434;
        if (string.IsNullOrWhiteSpace(host)) return usual;
        host = host.Trim().Trim('"', '\'');
        int scheme = host.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0) host = host[(scheme + 3)..];
        host = host.Split('/')[0];
        int colon = host.LastIndexOf(':');
        // Several colons without brackets are an IPv6 address on its own.
        if (colon < 0 || host.IndexOf(':') != colon && !host.Contains("]:")) return usual;
        return int.TryParse(host[(colon + 1)..], out int port) && port is > 0 and < 65536 ? port : usual;
    }

    /// <summary>Each loaded model runs in a child process of the server.</summary>
    public static IEnumerable<int> Runners(DesktopState desktop) => desktop.Processes
        .Where(p => p.Value.Parent != p.Key && desktop.Processes.TryGetValue(p.Value.Parent, out var parent)
            && parent.Name.ToLowerInvariant() is "ollama.exe" or "ollama" && p.Value.Name.Contains("llama", StringComparison.OrdinalIgnoreCase))
        .Select(p => p.Key);

    /// <returns>null when the page is not Ollama's.</returns>
    public SessionReading? Read(string page, TimeSpan cpu, HashSet<int> runners, DateTime now)
    {
        var ends = new Dictionary<string, DateTime>();
        try
        {
            using var doc = JsonDocument.Parse(page);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("models", out var models)) return null;
            if (models.ValueKind == JsonValueKind.Array)
                foreach (var m in models.EnumerateArray())
                    if (m.ValueKind == JsonValueKind.Object && m.TryGetProperty("name", out var n) && n.GetString() is { } name)
                        ends[name] = m.TryGetProperty("expires_at", out var e) && e.TryGetDateTimeOffset(out var at) ? at.UtcDateTime : default;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }

        if (last is { } before && now > before.At)
        {
            // A model that starts or stops changes the sum, so only the same processes are compared.
            if (runners.Count > 0 && runners.SetEquals(before.Runners) && (cpu - before.Cpu).TotalSeconds > BusyShare * (now - before.At).TotalSeconds) active = now;
            // Ollama puts off unloading a model at the end of every answer, and all through its first one.
            if (ends.Any(p => before.Ends.TryGetValue(p.Key, out var end) && p.Value - end > SameMoment)) active = now;
            if (runners.Except(before.Runners).Any()) active = now;
        }
        last = (now, cpu, runners, ends);

        bool busy = now - active < Linger;
        since = busy ? since ?? now : null;
        worked |= busy;
        string? model = ends.OrderByDescending(p => p.Value).Select(p => Short(p.Key)).FirstOrDefault();
        return new(busy ? SessionPhase.Busy : worked ? SessionPhase.Finished : SessionPhase.Idle, busy ? ends.Count == 0 ? "loading model" : "writing" : null, null, now)
        {
            Id = "ollama", Started = since, Live = true, Model = model,
        };
    }

    /// <summary>"hf.co/someone/llama3.2:latest" is shown as "llama3.2".</summary>
    private static string Short(string name)
    {
        name = name[(name.LastIndexOf('/') + 1)..];
        return name.EndsWith(":latest", StringComparison.Ordinal) ? name[..^7] : name;
    }
}

/// <summary>Works out what ComfyUI makes, from the kinds of node in the running workflow. Their contents are not read.</summary>
public sealed class ComfyReader
{
    public const string Painting = "painting", Retouching = "editing image", Filming = "making video", Cutting = "editing video", Sound = "making sound";

    private DateTime? since;
    private bool worked;
    private string detail = Painting;

    /// <summary>Jobs left, from the small status page. null when it is not ComfyUI's.</summary>
    public static int? Remaining(string page)
    {
        try
        {
            using var doc = JsonDocument.Parse(page);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("exec_info", out var info)
                && info.ValueKind == JsonValueKind.Object && info.TryGetProperty("queue_remaining", out var left) && left.TryGetInt32(out int n) ? n : null;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    public SessionReading Read(string? queue, int remaining, DateTime now)
    {
        bool busy = remaining > 0;
        if (busy && queue is not null) detail = Describe(Nodes(queue)) ?? detail;
        since = busy ? since ?? now : null;
        worked |= busy;
        return new(busy ? SessionPhase.Busy : worked ? SessionPhase.Finished : SessionPhase.Idle, busy ? detail : null, null, now) { Id = "comfyui", Started = since, Live = true };
    }

    /// <summary>The node types of the job that runs now. An entry holds its number, id, workflow and more.</summary>
    public static List<string> Nodes(string queue)
    {
        var types = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(queue);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("queue_running", out var running) || running.ValueKind != JsonValueKind.Array) return types;
            foreach (var job in running.EnumerateArray())
            {
                if (job.ValueKind != JsonValueKind.Array || job.GetArrayLength() < 3 || job[2].ValueKind != JsonValueKind.Object) continue;
                foreach (var node in job[2].EnumerateObject())
                    if (node.Value.ValueKind == JsonValueKind.Object && node.Value.TryGetProperty("class_type", out var type) && type.ValueKind == JsonValueKind.String) types.Add(type.GetString()!);
            }
        }
        catch (JsonException) { /* Cut off or not JSON: the last answer stands. */ }
        return types;
    }

    /// <summary>What comes out decides between picture, video and sound; what goes in decides whether it is edited.</summary>
    public static string? Describe(IReadOnlyCollection<string> nodes)
    {
        if (nodes.Count == 0) return null;
        bool Has(params string[] parts) => nodes.Any(n => parts.Any(p => n.Contains(p, StringComparison.OrdinalIgnoreCase)));
        bool video = Has("SaveVideo", "CreateVideo", "PreviewVideo", "VideoCombine", "SaveWEBM", "SaveAnimated"), picture = Has("SaveImage", "PreviewImage");
        // Some picture models borrow a video node, so without a video at the end a saved picture wins.
        if (video || !picture && Has("Video", "AnimateDiff")) return Has("LoadVideo") ? Cutting : Filming;
        if (!picture && Has("SaveAudio", "PreviewAudio")) return Sound;
        return Has("LoadImage", "Inpaint") ? Retouching : Painting;
    }
}
