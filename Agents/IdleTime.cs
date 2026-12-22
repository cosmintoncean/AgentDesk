using System.Runtime.InteropServices;

namespace AgentDesk.Agents;

/// <summary>Time since the last key press or mouse move anywhere in Windows.</summary>
internal static class IdleTime
{
    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Time; }

    [DllImport("user32.dll")]
    private static extern bool GetLastInputInfo(ref LastInput info);

    public static TimeSpan Now
    {
        get
        {
            var info = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
            return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
        }
    }
}
