using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentDesk;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private bool? codexOverride, claudeOverride, grokOverride;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => PlaceOnTaskbar();
        poll.Tick += (_, _) => RefreshStatuses();
        poll.Start();
        RefreshStatuses();
        var menu = new System.Windows.Controls.ContextMenu();
        menu.Items.Add(Menu("Codex · cycle status mode", () => { codexOverride = Next(codexOverride); RefreshStatuses(); }));
        menu.Items.Add(Menu("Claude · cycle status mode", () => { claudeOverride = Next(claudeOverride); RefreshStatuses(); }));
        menu.Items.Add(Menu("Grok · cycle status mode", () => { grokOverride = Next(grokOverride); RefreshStatuses(); }));
        menu.Items.Add(new System.Windows.Controls.Separator());
        menu.Items.Add(Menu("Hide companions", Hide));
        ContextMenu = menu;
    }

    private static System.Windows.Controls.MenuItem Menu(string label, Action action)
    {
        var item = new System.Windows.Controls.MenuItem { Header = label };
        item.Click += (_, _) => action();
        return item;
    }

    private static bool? Next(bool? current) => current switch { null => true, true => false, _ => null };

    private void PlaceOnTaskbar()
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - Width - 20;
        Top = area.Bottom - Height - 12;
    }

    private void WindowDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private static bool HasProcess(string fragment)
    {
        try { return Process.GetProcesses().Any(p => { try { return p.ProcessName.Contains(fragment, StringComparison.OrdinalIgnoreCase); } catch { return false; } }); }
        catch { return false; }
    }

    private void RefreshStatuses()
    {
        SetStatus(CodexState, CodexDot, codexOverride ?? HasProcess("codex"));
        SetStatus(ClaudeState, ClaudeDot, claudeOverride ?? HasProcess("claude"));
        SetStatus(GrokState, GrokDot, grokOverride ?? HasProcess("grok"));
    }

    private static void SetStatus(System.Windows.Controls.TextBlock label, System.Windows.Shapes.Ellipse dot, bool active)
    {
        label.Text = active ? "At work" : "Ready";
        dot.Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(active ? "#FFFFB86B" : "#FF51D3A0"));
    }
}
