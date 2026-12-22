using System.Diagnostics;
using System.Runtime.InteropServices;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Brings an agent's window forward. A CLI has no window, so its terminal or editor is used.</summary>
internal static class WindowFocus
{
    public static bool Focus(AgentKind agent)
    {
        var parents = Snapshot();
        foreach (var (id, entry) in parents)
        {
            if (!AgentMonitor.Matches(entry.Name, agent)) continue;
            int current = id;
            for (int hops = 0; hops < 10 && parents.TryGetValue(current, out var at); hops++, current = at.Parent)
            {
                // Everything started from the desktop descends from Explorer, which is never the answer.
                if (at.Name.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)) break;
                IntPtr window = MainWindow(current);
                if (window == IntPtr.Zero) continue;
                if (IsIconic(window)) ShowWindow(window, 9);
                SetForegroundWindow(window);
                return true;
            }
        }
        return false;
    }

    private static IntPtr MainWindow(int id)
    {
        try { using var p = Process.GetProcessById(id); return p.MainWindowHandle; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return IntPtr.Zero; }
    }

    private static Dictionary<int, (int Parent, string Name)> Snapshot()
    {
        var all = new Dictionary<int, (int, string)>();
        IntPtr snapshot = CreateToolhelp32Snapshot(2, 0);
        if (snapshot == new IntPtr(-1)) return all;
        try
        {
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (bool more = Process32First(snapshot, ref entry); more; more = Process32Next(snapshot, ref entry))
                all[(int)entry.Id] = ((int)entry.ParentId, entry.Name);
        }
        finally { CloseHandle(snapshot); }
        return all;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public IntPtr HeapId;
        public uint ModuleId, Threads, ParentId;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
}
