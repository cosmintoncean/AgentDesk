using System.Runtime.InteropServices;
using System.Text;

namespace AgentDesk.Agents;

/// <summary>Reads the running processes and visible windows from Windows.</summary>
internal static class Desktop
{
    public static DesktopState Read() => new(Processes(), Windows());

    private static List<OpenWindow> Windows()
    {
        var all = new List<OpenWindow>();
        EnumWindows((window, _) =>
        {
            // Minimised windows and those on other virtual desktops count as visible.
            if (!IsWindowVisible(window) || GetWindowTextLength(window) is not (> 0 and var length)) return true;
            var title = new StringBuilder(length + 1);
            GetWindowText(window, title, title.Capacity);
            GetWindowThreadProcessId(window, out uint process);
            all.Add(new(window, (int)process, title.ToString()));
            return true;
        }, 0);
        return all;
    }

    private static Dictionary<int, (int Parent, string Name)> Processes()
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

    private delegate bool WindowCallback(nint window, nint state);

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint id);
    [DllImport("kernel32.dll", EntryPoint = "Process32FirstW", CharSet = CharSet.Unicode)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", EntryPoint = "Process32NextW", CharSet = CharSet.Unicode)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, nint state);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
}
