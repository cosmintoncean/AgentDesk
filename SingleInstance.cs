using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AgentDesk;

/// <summary>A new launch asks the running copy of this same executable to close, then takes its place.</summary>
internal sealed class SingleInstance : IDisposable
{
    private readonly EventWaitHandle quit;
    private readonly RegisteredWaitHandle registration;

    private SingleInstance(string name, Action onReplaced)
    {
        quit = new EventWaitHandle(false, EventResetMode.ManualReset, name);
        registration = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => onReplaced(), null, Timeout.Infinite, true);
    }

    public static SingleInstance Replace(Action onReplaced)
    {
        string path = Path.GetFullPath(Environment.ProcessPath ?? "AgentDesk.exe");
        string name = @"Local\AgentDesk-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..16];
        if (EventWaitHandle.TryOpenExisting(name, out var running))
            using (running) running.Set();

        foreach (var other in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            using (other)
                try
                {
                    if (other.Id == Environment.ProcessId || !string.Equals(other.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase)) continue;
                    // Copies from before this class existed do not listen, so they are ended after a short wait.
                    if (!other.WaitForExit(3000)) { other.Kill(); other.WaitForExit(2000); }
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { /* Already gone, or not ours. */ }
        return new SingleInstance(name, onReplaced);
    }

    public void Dispose()
    {
        registration.Unregister(null);
        quit.Dispose();
    }
}
