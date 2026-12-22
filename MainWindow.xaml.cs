using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentDesk;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(3) };
    private readonly DispatcherTimer motion = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer messageCycle = new() { Interval = TimeSpan.FromSeconds(7) };
    private bool? codexOverride, claudeOverride, grokOverride;
    private bool codexWorking, claudeWorking, grokWorking;
    private bool codexWasWorking, claudeWasWorking, grokWasWorking;
    private int codexPhrase, claudePhrase, grokPhrase, motionFrame;
    private static readonly string[] CodexPhrases = ["Tracing the logic…", "Checking the diff…", "Untangling a bug…", "Running the tests…", "Polishing the fix…"];
    private static readonly string[] ClaudePhrases = ["Thinking it through…", "Shaping a reply…", "Finding the right words…", "Reviewing the details…", "Making it clearer…"];
    private static readonly string[] GrokPhrases = ["Connecting the dots…", "Scanning the signals…", "Following a lead…", "Crunching the data…", "Checking what’s new…"];

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => PlaceOnTaskbar();
        poll.Tick += (_, _) => RefreshStatuses();
        motion.Tick += (_, _) => AnimateCompanions();
        messageCycle.Tick += (_, _) => CycleMessages();
        poll.Start();
        motion.Start();
        messageCycle.Start();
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
        codexWorking = codexOverride ?? HasProcess("codex");
        claudeWorking = claudeOverride ?? HasProcess("claude");
        grokWorking = grokOverride ?? HasProcess("grok");
        SetStatus(CodexState, CodexDot, CodexBubble, CodexMessage, codexWorking, CodexPhrases, ref codexPhrase, ref codexWasWorking);
        SetStatus(ClaudeState, ClaudeDot, ClaudeBubble, ClaudeMessage, claudeWorking, ClaudePhrases, ref claudePhrase, ref claudeWasWorking);
        SetStatus(GrokState, GrokDot, GrokBubble, GrokMessage, grokWorking, GrokPhrases, ref grokPhrase, ref grokWasWorking);
    }

    private static void SetStatus(System.Windows.Controls.TextBlock label, System.Windows.Shapes.Ellipse dot,
        System.Windows.Controls.Border bubble, System.Windows.Controls.TextBlock message, bool active,
        string[] phrases, ref int phraseIndex, ref bool wasWorking)
    {
        label.Text = active ? "At work" : "Ready";
        dot.Fill = new SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(active ? "#FFFFB86B" : "#FF51D3A0"));
        bubble.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        if (active && !wasWorking)
        {
            phraseIndex = 0;
            message.Text = phrases[phraseIndex];
        }
        wasWorking = active;
    }

    private void CycleMessages()
    {
        CycleMessage(codexWorking, CodexMessage, CodexPhrases, ref codexPhrase);
        CycleMessage(claudeWorking, ClaudeMessage, ClaudePhrases, ref claudePhrase);
        CycleMessage(grokWorking, GrokMessage, GrokPhrases, ref grokPhrase);
    }

    private static void CycleMessage(bool active, System.Windows.Controls.TextBlock message, string[] phrases, ref int index)
    {
        if (!active) return;
        index = (index + 1) % phrases.Length;
        message.Text = phrases[index];
    }

    private void AnimateCompanions()
    {
        motionFrame++;
        Animate(CodexMini, CodexKeyboard, CodexBubble, codexWorking, motionFrame);
        Animate(ClaudeMini, ClaudeKeyboard, ClaudeBubble, claudeWorking, motionFrame + 2);
        Animate(GrokMini, GrokKeyboard, GrokBubble, grokWorking, motionFrame + 4);
    }

    private static void Animate(System.Windows.FrameworkElement mini, System.Windows.FrameworkElement keyboard,
        System.Windows.Controls.Border bubble, bool active, int frame)
    {
        if (mini.RenderTransform is System.Windows.Media.TranslateTransform transform)
            transform.Y = Math.Sin(frame * (active ? 0.72 : 0.26)) * (active ? 2.2 : 0.8);
        keyboard.Opacity = active && frame % 2 == 0 ? 0.62 : 1;
        if (active)
        {
            bubble.Margin = new Thickness(0, 2 + Math.Sin(frame * 0.14) * 2, 0, 0);
            bubble.Opacity = 0.87 + (Math.Sin(frame * 0.14) + 1) * 0.065;
        }
    }
}
