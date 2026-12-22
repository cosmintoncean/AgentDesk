using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace AgentDesk;

public partial class App : System.Windows.Application
{
    private NotifyIcon? tray;
    private MainWindow? window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        window = (MainWindow)MainWindow;
        tray = new NotifyIcon
        {
            Text = "Agent Desk — companions at work",
            Icon = SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip()
        };
        tray.ContextMenuStrip.Items.Add("Show / hide companions", null, (_, _) => ToggleWindow());
        tray.ContextMenuStrip.Items.Add("Quit Agent Desk", null, (_, _) => Shutdown());
        tray.DoubleClick += (_, _) => ToggleWindow();
        _ = AppUpdateService.RunAsync();
    }

    private void ToggleWindow()
    {
        if (window is null) return;
        if (window.IsVisible) window.Hide(); else window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (tray is not null) { tray.Visible = false; tray.Dispose(); }
        base.OnExit(e);
    }
}
