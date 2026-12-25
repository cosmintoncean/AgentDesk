using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AgentDesk.Agents;
using AgentDesk.Art;
using AgentDesk.Office;

namespace AgentDesk;

public partial class MainWindow : Window
{
    private const int EdgeGap = 12;

    private readonly DispatcherTimer motion = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(60) };
    private readonly DispatcherTimer poll = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly WriteableBitmap bitmap = new(OfficeArt.Width, OfficeArt.Height, 96, 96, PixelFormats.Bgra32, null);
    private readonly Dictionary<AgentKind, bool?> forced = Enum.GetValues<AgentKind>().ToDictionary(a => a, _ => (bool?)null);
    private Dictionary<AgentKind, AgentStatus> statuses = [];
    private readonly OfficeSettings settings;
    private readonly HookBoard hooks = new();
    private readonly HookServer server;
    private readonly AgentMonitor monitor;
    private readonly CloudSessions cloud;
    private readonly LocalStudio studio;
    private readonly Attention attention = new();
    private readonly CiWatcher ci = new();
    private readonly Recap recap = new(Path.Combine(OfficeSettings.Folder, "today.json"));
    private readonly ApprovalWindow approvals = new();
    private Popup? card;
    private readonly DispatcherTimer hover = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly Dictionary<AgentKind, CheckResult> lastChecks = [];
    private readonly HashSet<AgentKind> phoned = [];
    private readonly OfficeSim sim = new();
    private readonly OfficeArt art = LoadArt();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private List<Mini> minis = [];
    private bool polling, pollAgain, dragging, pressedBoard, pressedPet, boardOpen;
    /// <summary>Mouse on the screen when the button went down, and where the window was.</summary>
    private System.Drawing.Point? pressedAt;
    private System.Windows.Point windowAt;
    private AgentKind? pressedAgent;

    /// <summary>Raised with a short text when an agent needs the user, and again for a few reminders.</summary>
    public event Action<string>? AgentWaiting;

    internal MainWindow(OfficeSettings settings)
    {
        this.settings = settings;
        server = new HookServer(hooks, settings.HookToken) { ApprovalsEnabled = settings.Approvals };
        studio = new LocalStudio(Desktop.Read, LocalStudio.CpuTime) { WatchOllama = settings.Ollama, WatchComfy = settings.ComfyUI };
        monitor = new AgentMonitor(hooks, Desktop.Read, studio);
        cloud = new CloudSessions(hooks);
        InitializeComponent();
        Office.Source = bitmap;
        ContextMenu = new ContextMenu();
        ContextMenu.Opened += (_, _) => FillMenu(ContextMenu);
        FillMenu(ContextMenu);
        sim.Pet = settings.Pet;
        RestorePosition();
        // The monitor is only known once the window exists.
        SourceInitialized += (_, _) => UpdateView();
        // Alt+F4 hides, like the menu does. Quit is in the tray, and Shutdown ignores this.
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        motion.Tick += (_, _) => Step();
        poll.Tick += (_, _) => Poll();
        hover.Tick += (_, _) => { hover.Stop(); ShowHover(); };
        MouseLeave += (_, _) => CloseCard();
        IsVisibleChanged += (_, _) => { if (!IsVisible) CloseCard(); };
        LocationChanged += (_, _) => PlaceApprovals();
        approvals.SizeChanged += (_, _) => PlaceApprovals();
        // Hook events arrive on background threads.
        server.Changed += () => Dispatcher.BeginInvoke(Poll);
        studio.Changed += () => Dispatcher.BeginInvoke(Poll);
        cloud.Changed += () => Dispatcher.BeginInvoke(Poll);
        server.ApprovalOpened += a => Dispatcher.BeginInvoke(() => { approvals.Add(a); PlaceApprovals(); });
        server.ApprovalClosed += a => Dispatcher.BeginInvoke(() => approvals.Remove(a));
        server.Start();
        studio.Start();
        cloud.Follow(settings.CloudAddress);
        motion.Start();
        poll.Start();
        Step();
        Poll();
    }

    private static OfficeArt LoadArt()
    {
        using var stream = System.Windows.Application.GetResourceStream(new Uri("Assets/comaapps-logo.png", UriKind.Relative)).Stream;
        var frame = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var logo = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        var pixels = new uint[logo.PixelWidth * logo.PixelHeight];
        logo.CopyPixels(pixels, logo.PixelWidth * 4, 0);
        return new OfficeArt(pixels, logo.PixelWidth, logo.PixelHeight);
    }

    private void Step()
    {
        sim.Advance(clock.Elapsed.TotalSeconds);
        clock.Restart();
        if (!IsVisible && IsLoaded) return;
        minis = sim.Minis();
        uint[] frame = art.Render(minis, sim.View, sim.Door, sim.Tick, Ambience.At(DateTime.Now, settings.Decorations), Board(), sim.Animal);
        bitmap.WritePixels(new Int32Rect(0, 0, OfficeArt.Width, OfficeArt.Height), frame, OfficeArt.Width * 4, 0);
    }

    private BoardRow[] Board() => OfficeLayout.Desks.Select(a => recap[a]).Select(d => new BoardRow(d.Tasks, d.ChecksPassed, d.ChecksFailed)).ToArray();

    private async void Poll()
    {
        // An event during a poll must not wait for the next timer tick.
        if (polling) { pollAgain = true; return; }
        polling = true;
        try
        {
            do
            {
                pollAgain = false;
                var modes = new Dictionary<AgentKind, bool?>(forced);
                Apply(await Task.Run(() => monitor.Poll(modes)));
            }
            while (pollAgain);
            if (settings.WatchCi)
            {
                var places = statuses.Where(s => s.Value.Folder is not null).Select(s => (s.Key, s.Value.Folder!)).ToList();
                foreach (var check in await Task.Run(() => ci.Poll(places))) React(check);
            }
        }
        catch (Exception e) { Debug.WriteLine(e); /* One failed poll must not stop the office. */ }
        finally { polling = false; }
    }

    private void Apply(Dictionary<AgentKind, AgentStatus> result)
    {
        statuses = result;
        recap.Update(result, DateTime.Now);
        foreach (var check in hooks.TakeChecks()) React(check);
        foreach (var (agent, status) in result)
        {
            sim.SetStatus(agent, status);
            var alert = attention.Update(agent, status, settings.Reminders ? 5 : 0, DateTime.UtcNow);
            if (alert is Alert.NeedsYou or Alert.StillWaiting or Alert.GoneQuiet) AgentWaiting?.Invoke($"{agent} needs you");
            if (alert == Alert.Limited) AgentWaiting?.Invoke($"{agent} has reached its limit");
            Phone(agent, status, alert);
        }
    }

    private void React(CheckResult check)
    {
        lastChecks[check.Agent] = check;
        recap.Add(check);
        sim.React(check);
    }

    /// <summary>One message per wait, and only while nobody is at the PC.</summary>
    private void Phone(AgentKind agent, AgentStatus status, Alert alert)
    {
        if (status.State != AgentState.Waiting) phoned.Remove(agent);
        if (settings.PhoneAddress is not { } address || IdleTime.Now < TimeSpan.FromMinutes(3)) return;
        if (alert == Alert.Finished) _ = PhoneAlerts.Send(address, $"{agent} has finished.");
        else if (alert == Alert.Limited) _ = PhoneAlerts.Send(address, $"{agent} has reached its usage limit.");
        else if (status.State == AgentState.Waiting && phoned.Add(agent)) _ = PhoneAlerts.Send(address, $"{agent} needs you.");
    }

    /// <summary>Saves today's numbers and lets waiting agents go on in their terminals.</summary>
    public void Stop()
    {
        recap.Save(DateTime.Now);
        server.Dispose();
        cloud.Dispose();
        studio.Dispose();
    }

    // ---- Cards --------------------------------------------------------------------------------------------

    private void PlaceApprovals() => approvals.Place(new Rect(Left, Top, Width, Height), WorkArea());

    private void ShowHover()
    {
        if (!IsMouseOver || pressedAt is not null || MiniAt(Mouse.GetPosition(Office)) is not { } mini || !statuses.TryGetValue(mini.Agent, out var status)) return;
        var at = Mouse.GetPosition(this);
        ShowCard(Cards.Hover(mini.Agent, status, GitInfo.Branch(status.Folder), lastChecks.GetValueOrDefault(mini.Agent), DateTime.UtcNow), at.X + 18, at.Y + 14);
    }

    private void ShowCard(UIElement content, double x, double y)
    {
        CloseCard();
        // A popup keeps the size of its first content, so each card gets its own.
        card = new Popup
        {
            AllowsTransparency = true, IsHitTestVisible = false, Child = content,
            Placement = PlacementMode.Relative, PlacementTarget = this, HorizontalOffset = x, VerticalOffset = y, IsOpen = true,
        };
    }

    private void CloseCard()
    {
        hover.Stop();
        boardOpen = false;
        if (card is not null) card.IsOpen = false;
        card = null;
    }

    private Mini? MiniAt(System.Windows.Point at)
    {
        int index = art.HitTest((int)(at.X / 2), (int)(at.Y / 2));
        return index >= 0 && index < minis.Count ? minis[index] : null;
    }

    // ---- Mouse --------------------------------------------------------------------------------------------

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        // Look up the mini now: it may walk on while the button is down.
        var at = e.GetPosition(Office);
        pressedAgent = MiniAt(at)?.Agent;
        pressedBoard = art.HitsBoard((int)(at.X / 2), (int)(at.Y / 2));
        pressedPet = art.HitsAnimal((int)(at.X / 2), (int)(at.Y / 2));
        pressedAt = System.Windows.Forms.Cursor.Position;
        windowAt = new(Left, Top);
        dragging = false;
        CaptureMouse();
    }

    // The window follows the mouse itself, measured on the screen so that a late window move cannot add up. DragMove would block in a system loop that a quick click can upset.
    private void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (pressedAt is not { } start)
        {
            if (!boardOpen) { CloseCard(); hover.Start(); }
            return;
        }
        CloseCard();
        var now = System.Windows.Forms.Cursor.Position;
        var moved = new Vector(now.X - start.X, now.Y - start.Y);
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target) moved = target.TransformFromDevice.Transform(moved);
        dragging |= Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (!dragging) return;
        Left = windowAt.X + moved.X;
        Top = windowAt.Y + moved.Y;
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        bool click = pressedAt is not null && !dragging;
        ReleaseMouseCapture();
        if (click && pressedAgent is { } agent) WindowFocus.Focus(agent);
        else if (click && pressedPet) sim.StrokePet();
        else if (click && pressedBoard)
        {
            bool open = !boardOpen;
            CloseCard();
            if (!open) return;
            var at = e.GetPosition(this);
            ShowCard(Cards.Today(recap), at.X + 18, at.Y + 14);
            boardOpen = true;
        }
    }

    /// <summary>Ends a press however it ends, including when another window takes the mouse.</summary>
    private void OnCaptureLost(object sender, System.Windows.Input.MouseEventArgs e)
    {
        pressedAt = null;
        if (!dragging) return;
        dragging = false;
        UpdateView();
        SavePosition();
    }

    private void FillMenu(ContextMenu menu)
    {
        menu.Items.Clear();
        foreach (var agent in Enum.GetValues<AgentKind>())
        {
            string mode = forced[agent] switch { null => "auto", true => "forced working", false => "forced ready" };
            Add($"{agent}: {mode}", () =>
            {
                forced[agent] = forced[agent] switch { null => true, true => false, _ => null };
                Poll();
            });
        }
        menu.Items.Add(new Separator());
        Add("Snap to bottom right", () => Snap(true, true));
        Add("Snap to bottom left", () => Snap(false, true));
        Add("Snap to top right", () => Snap(true, false));
        Add("Snap to top left", () => Snap(false, false));
        menu.Items.Add(new Separator());
        foreach (var agent in HookConfig.Agents) Toggle($"Live updates from {agent}", HookConfig.IsConnected(agent), on => Connect(agent, on));
        Toggle("Approve from the office", settings.Approvals, on => server.ApprovalsEnabled = settings.Approvals = on);
        Toggle("Remind me when an agent is stuck", settings.Reminders, on => settings.Reminders = on);
        Toggle("Watch GitHub CI", settings.WatchCi, on => settings.WatchCi = on);
        Toggle("Ollama in the office", settings.Ollama, on => { studio.WatchOllama = settings.Ollama = on; Poll(); });
        Toggle("ComfyUI in the office", settings.ComfyUI, on => { studio.WatchComfy = settings.ComfyUI = on; Poll(); });
        Toggle("Seasonal decorations", settings.Decorations, on => settings.Decorations = on);
        foreach (var kind in Enum.GetValues<AnimalKind>())
            Toggle($"Office {kind.ToString().ToLowerInvariant()}", settings.Pet == kind, on => sim.Pet = settings.Pet = on ? kind : null);
        Add("Claude cloud sessions…", () => new CloudWindow(settings, cloud).Show()).IsChecked = settings.CloudAddress is not null;
        Add("Phone alerts…", () => new PhoneWindow(settings).Show()).IsChecked = settings.PhoneAddress is not null;
        menu.Items.Add(new Separator());
        Add($"Check for updates (version {AppUpdateService.CurrentText})", async () => Tell(await AppUpdateService.CheckNowAsync()));
        Add("Hide office", Hide);

        MenuItem Add(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
            return item;
        }
        void Toggle(string label, bool on, Action<bool> change) =>
            Add(label, () => { change(!on); settings.Save(); }).IsChecked = on;
    }

    private static void Tell(string text) => System.Windows.MessageBox.Show(text, "Agent Desk");

    /// <summary>Adds or removes this app's hooks in an agent's own settings, after asking.</summary>
    private void Connect(AgentKind agent, bool on)
    {
        string file = HookConfig.FilePath(agent);
        string question = on
            ? $"Agent Desk will add hooks to {file}. {agent} then reports when a turn starts, stops or needs you. Your other settings stay as they are, and a copy of the file is kept.\n\nAdd the hooks?"
            : $"Remove Agent Desk's hooks from {file}?";
        if (System.Windows.MessageBox.Show(question, "Agent Desk", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        string? problem = HookConfig.Apply(agent, on ? HookConfig.WriteScript(OfficeSettings.Folder, settings.HookToken, HookServer.DefaultPort) : null);
        if (problem is not null) Tell(problem);
        else if (on)
            Tell(agent switch
            {
                AgentKind.Codex => "Done. Restart Codex. It will ask you to review the new hooks; they only run once you trust them.",
                AgentKind.Grok => "Done. Restart Grok. It reports when it needs you, but approving is only possible in its own window.",
                _ => "Done. Sessions you start from now on report to the office.",
            });
    }

    // ---- Position -----------------------------------------------------------------------------------------

    private void SavePosition()
    {
        (settings.Left, settings.Top, settings.Tall) = (Left, Top, Height);
        settings.Save();
    }

    private void RestorePosition()
    {
        var desk = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // Ignore a position left on a monitor that is no longer there.
        if (settings is { Left: { } left, Top: { } top } && desk.Contains(new System.Windows.Point(left + Width / 2, top + settings.Tall / 2)))
        {
            (Left, Top) = (left, top);
            // A version with a taller room keeps its lower edge in place on the lower half of the screen.
            var area = WorkArea();
            if (top + settings.Tall / 2 > area.Top + area.Height / 2) Top = top + settings.Tall - Height;
            UpdateView();
        }
        else Snap(true, true, save: false);
    }

    private void Snap(bool right, bool bottom, bool save = true)
    {
        var area = WorkArea();
        Left = right ? area.Right - Width - EdgeGap : area.Left + EdgeGap;
        Top = bottom ? area.Bottom - Height - EdgeGap : area.Top + EdgeGap;
        UpdateView();
        if (save) SavePosition();
    }

    /// <summary>The office is drawn for the right half of the screen, and mirrored on the left.</summary>
    private void UpdateView()
    {
        var area = WorkArea();
        sim.View = new OfficeView(FlipX: Left + Width / 2 < area.Left + area.Width / 2);
    }

    /// <summary>Work area of the monitor the office is on, in WPF units.</summary>
    private Rect WorkArea()
    {
        // Before the window is on screen it has no monitor yet.
        if (PresentationSource.FromVisual(this)?.CompositionTarget is not { } target) return SystemParameters.WorkArea;
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        var area = System.Windows.Forms.Screen.FromHandle(handle).WorkingArea;
        return Rect.Transform(new Rect(area.X, area.Y, area.Width, area.Height), target.TransformFromDevice);
    }
}
