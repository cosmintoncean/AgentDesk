using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Background: a process is left running, but there is nothing the user would call an open app.</summary>
public enum Presence { None, Background, Open }

public sealed record OpenWindow(nint Handle, int Process, string Title);

/// <param name="Processes">Parent and file name of each process, by id.</param>
/// <param name="Windows">Visible windows with a title, front to back.</param>
public sealed record DesktopState(IReadOnlyDictionary<int, (int Parent, string Name)> Processes, IReadOnlyList<OpenWindow> Windows);

/// <summary>Decides which agents are open, from the processes and windows on the desktop.</summary>
public sealed class PresenceFinder
{
    // A browser window only shows the title of its front tab, so an agent's tab is remembered for a while.
    private static readonly TimeSpan KeepTab = TimeSpan.FromMinutes(30);
    private static readonly HashSet<string> Shells = new(StringComparer.OrdinalIgnoreCase) { "cmd", "powershell", "pwsh", "bash", "sh", "zsh", "fish", "nu", "WindowsTerminal", "wezterm-gui", "alacritty", "mintty" };
    private static readonly HashSet<string> Editors = new(StringComparer.OrdinalIgnoreCase) { "Code", "Code - Insiders", "VSCodium", "Cursor", "Windsurf", "Zed", "devenv", "idea64", "rider64", "pycharm64", "webstorm64" };
    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "arc", "zen", "librewolf" };

    private readonly Dictionary<(AgentKind Agent, nint Window), DateTime> tabs = [];

    public Presence Find(AgentKind agent, DesktopState desktop, DateTime now)
    {
        foreach (var w in desktop.Windows)
            if (IsAgentPage(agent, w, desktop)) tabs[(agent, w.Handle)] = now;
        var handles = desktop.Windows.Select(w => w.Handle).ToHashSet();
        foreach (var key in tabs.Where(t => !handles.Contains(t.Key.Window) || now - t.Value > KeepTab).Select(t => t.Key).ToList()) tabs.Remove(key);
        if (tabs.Keys.Any(k => k.Agent == agent)) return Presence.Open;

        var found = Presence.None;
        foreach (var (id, process) in desktop.Processes)
        {
            if (!AgentMonitor.Matches(process.Name, agent)) continue;
            if (IsOpen(id, desktop)) return Presence.Open;
            found = Presence.Background;
        }
        return found;
    }

    /// <summary>
    /// Has a window, or was started from a shell. A shell counts without a window because Windows Terminal is often not
    /// its parent. An editor's window does not count: extensions keep their agent running in the background.
    /// Grok Build is an editor itself, so its own window does.
    /// </summary>
    private static bool IsOpen(int id, DesktopState desktop)
    {
        foreach (var (at, name) in Ancestors(id, desktop))
        {
            if (at == id && desktop.Windows.Any(w => w.Process == id)) return true;
            if (at != id && Shells.Contains(name)) return true;
            if (Editors.Contains(name)) return false;
            if (desktop.Windows.Any(w => w.Process == at)) return true;
        }
        return false;
    }

    /// <summary>The process itself, its parent, and so on, up to but without Explorer.</summary>
    public static IEnumerable<(int Id, string Name)> Ancestors(int id, DesktopState desktop)
    {
        for (int hops = 0; hops < 10 && desktop.Processes.TryGetValue(id, out var at); hops++, id = at.Parent)
        {
            string name = Bare(at.Name);
            if (name.Equals("explorer", StringComparison.OrdinalIgnoreCase)) yield break;
            yield return (id, name);
        }
    }

    /// <summary>The agent's web page in a browser, or its page installed as an app.</summary>
    public static bool IsAgentPage(AgentKind agent, OpenWindow window, DesktopState desktop)
    {
        if (!desktop.Processes.TryGetValue(window.Process, out var owner) || !Browsers.Contains(Bare(owner.Name))) return false;
        return window.Title.Split([" - ", " | ", " — ", " – ", " / "], StringSplitOptions.TrimEntries).Any(part => part.Equals(agent.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    private static string Bare(string name) => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
}
