using System.Runtime.InteropServices;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Brings an agent's window forward. A CLI has no window, so its terminal or editor is used.</summary>
internal static class WindowFocus
{
    public static bool Focus(AgentKind agent)
    {
        var desktop = Desktop.Read();
        foreach (var (id, process) in desktop.Processes)
        {
            if (!AgentMonitor.Matches(process.Name, agent)) continue;
            foreach (var (at, _) in PresenceFinder.Ancestors(id, desktop))
                if (desktop.Windows.FirstOrDefault(w => w.Process == at) is { } window) return Show(window);
        }
        return desktop.Windows.FirstOrDefault(w => PresenceFinder.IsAgentPage(agent, w, desktop)) is { } page && Show(page);
    }

    private static bool Show(OpenWindow window)
    {
        if (IsIconic(window.Handle)) ShowWindow(window.Handle, 9);
        SetForegroundWindow(window.Handle);
        return true;
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
}
