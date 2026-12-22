using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Threading;

namespace AgentDesk;

public partial class App : System.Windows.Application
{
    private readonly DispatcherTimer flash = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private SingleInstance? instance;
    private NotifyIcon? tray;
    private MainWindow? window;
    private int flashesLeft;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        instance = SingleInstance.Replace(() => Dispatcher.BeginInvoke(Shutdown));
        window = new MainWindow();
        MainWindow = window;
        window.AgentWaiting += OnAgentWaiting;

        tray = new NotifyIcon
        {
            Text = "Agent Desk",
            Icon = SystemIcons.Application,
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
        tray.Icon = flashesLeft > 0 && flashesLeft % 2 == 1 ? SystemIcons.Warning : SystemIcons.Application;
        if (flashesLeft > 0) return;
        flash.Stop();
        tray.Text = "Agent Desk";
    }

    protected override void OnExit(ExitEventArgs e)
    {
        flash.Stop();
        if (tray is not null) { tray.Visible = false; tray.Dispose(); }
        instance?.Dispose();
        base.OnExit(e);
    }
}
