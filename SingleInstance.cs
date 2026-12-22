using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace AgentDesk;

/// <summary>
/// Keeps one office per signed-in user, whichever folder it was started from. A new launch asks the running copy to
/// close, then takes its place. Create and dispose it on the same thread.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string ProcessName = "AgentDesk", QuitName = @"Local\AgentDesk-quit", OwnerName = @"Local\AgentDesk-owner";
    private readonly Mutex owner;
    private readonly EventWaitHandle quit;
    private readonly RegisteredWaitHandle registration;

    private SingleInstance(Mutex owner, Action onReplaced)
    {
        this.owner = owner;
        quit = new EventWaitHandle(false, EventResetMode.ManualReset, QuitName);
        registration = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => onReplaced(), null, Timeout.Infinite, true);
    }

    /// <returns>null when another copy could not be replaced, so this one must not open.</returns>
    public static SingleInstance? Replace(Action onReplaced)
    {
        var owner = new Mutex(false, OwnerName);
        bool owned = false;
        // Ask again on every try: the other copy may still be starting.
        for (int i = 0; i < 25 && !owned; i++)
        {
            Signal(QuitName);
            owned = Wait(owner, 200);
        }
        CloseOthers();
        if (!owned && !Wait(owner, 3000)) { owner.Dispose(); return null; }
        return new SingleInstance(owner, onReplaced);
    }

    private static bool Wait(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; /* Its owner was ended. The mutex is ours now. */ }
    }

    private static void Signal(string name)
    {
        if (!EventWaitHandle.TryOpenExisting(name, out var running)) return;
        using (running) running.Set();
    }

    /// <summary>Ends copies that did not leave by themselves, which includes versions that know nothing of the mutex.</summary>
    private static void CloseOthers()
    {
        using var self = Process.GetCurrentProcess();
        foreach (var other in Process.GetProcessesByName(ProcessName))
            using (other)
                try
                {
                    if (other.Id == self.Id || other.SessionId != self.SessionId) continue;
                    // Version 1.0 listens on a name made from its own path.
                    if (other.MainModule?.FileName is { } path)
                        Signal(@"Local\AgentDesk-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())))[..16]);
                    if (!other.WaitForExit(3000)) { other.Kill(); other.WaitForExit(2000); }
                }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { /* Already gone, or not ours. */ }
    }

    public void Dispose()
    {
        registration.Unregister(null);
        quit.Dispose();
        owner.ReleaseMutex();
        owner.Dispose();
    }
}
