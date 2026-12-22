using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;
using AgentDesk.Agents;
using AgentDesk.Art;
using AgentDesk.Office;

namespace AgentDesk;

public partial class App : System.Windows.Application
{
    private readonly DispatcherTimer flash = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private SingleInstance? instance;
    private NotifyIcon? tray;
    private MainWindow? window;
    private Icon? icon;
    private int flashesLeft;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Contains("--disconnect"))
        {
            // Run by the uninstaller, so that no agent is left with hooks that lead nowhere.
            foreach (var agent in Enum.GetValues<AgentKind>()) HookConfig.Apply(agent, null);
            Shutdown();
            return;
        }
        instance = SingleInstance.Replace(() => Dispatcher.BeginInvoke(Shutdown));
        if (instance is null) { Shutdown(); return; }
        using (var stream = GetResourceStream(new Uri("Assets/AgentDesk.ico", UriKind.Relative)).Stream) icon = new Icon(stream, SystemInformation.SmallIconSize);
        window = new MainWindow(OfficeSettings.Load());
        MainWindow = window;
        window.AgentWaiting += OnAgentWaiting;

        tray = new NotifyIcon
        {
            Text = "Agent Desk",
            Icon = icon,
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };
        tray.ContextMenuStrip.Items.Add("Show / hide office", null, (_, _) => ToggleWindow());
        tray.ContextMenuStrip.Items.Add("Quit Agent Desk", null, (_, _) => Shutdown());
        tray.MouseClick += (_, args) => { if (args.Button == MouseButtons.Left) ToggleWindow(); };
        flash.Tick += (_, _) => Flash();

        window.Show();
        _ = AppUpdateService.RunAsync();
    }

    private void ToggleWindow()
    {
        if (window is null) return;
        if (window.IsVisible) window.Hide(); else window.Show();
    }

    private void OnAgentWaiting(string agent)
    {
        System.Media.SystemSounds.Exclamation.Play();
        if (window is { IsVisible: false }) window.Show();
        if (tray is not null) tray.Text = $"Agent Desk: {agent} needs you";
        flashesLeft = 16;
        flash.Start();
    }

    private void Flash()
    {
        if (tray is null) return;
        flashesLeft--;
        tray.Icon = flashesLeft > 0 && flashesLeft % 2 == 1 ? SystemIcons.Warning : icon;
        if (flashesLeft > 0) return;
        flash.Stop();
        tray.Text = "Agent Desk";
    }

    protected override void OnExit(ExitEventArgs e)
    {
        flash.Stop();
        window?.Stop();
        if (tray is not null) { tray.Visible = false; tray.Dispose(); }
        instance?.Dispose();
        base.OnExit(e);
    }
}
