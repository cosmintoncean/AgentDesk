using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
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
    private readonly Dictionary<AgentKind, AgentState> shown = [];
    private readonly AgentMonitor monitor = new();
    private readonly OfficeSim sim = new();
    private readonly OfficeArt art = LoadArt();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private List<Mini> minis = [];
    private bool polling, dragging;
    private System.Windows.Point? pressedAt;
    private AgentKind? pressedAgent;

    /// <summary>Raised once, with the agent's name, each time an agent starts to need the user.</summary>
    public event Action<string>? AgentWaiting;

    public MainWindow()
    {
        InitializeComponent();
        Office.Source = bitmap;
        ContextMenu = new ContextMenu();
        ContextMenu.Opened += (_, _) => FillMenu(ContextMenu);
        FillMenu(ContextMenu);
        RestorePosition();
        // The monitor is only known once the window exists.
        SourceInitialized += (_, _) => UpdateView();
        // Alt+F4 hides, like the menu does. Quit is in the tray, and Shutdown ignores this.
        Closing += (_, e) => { e.Cancel = true; Hide(); };
        motion.Tick += (_, _) => Step();
        poll.Tick += (_, _) => Poll();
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
        uint[] frame = art.Render(minis, sim.View, sim.Door, sim.Tick);
        bitmap.WritePixels(new Int32Rect(0, 0, OfficeArt.Width, OfficeArt.Height), frame, OfficeArt.Width * 4, 0);
    }

    private async void Poll()
    {
        if (polling) return;
        polling = true;
        try
        {
            var modes = new Dictionary<AgentKind, bool?>(forced);
            var result = await Task.Run(() => monitor.Poll(modes));
            foreach (var (agent, status) in result)
            {
                sim.SetStatus(agent, status);
                bool starts = status.State == AgentState.Waiting && shown.GetValueOrDefault(agent) != AgentState.Waiting;
                shown[agent] = status.State;
                if (starts) AgentWaiting?.Invoke(agent.ToString());
            }
        }
        catch (Exception e) { Debug.WriteLine(e); /* One failed poll must not stop the office. */ }
        finally { polling = false; }
    }

    // ---- Mouse --------------------------------------------------------------------------------------------

    private void OnPress(object sender, MouseButtonEventArgs e)
    {
        // Look up the mini now: it may walk on while the button is down.
        var at = e.GetPosition(Office);
        int index = art.HitTest((int)(at.X / 2), (int)(at.Y / 2));
        pressedAgent = index >= 0 && index < minis.Count ? minis[index].Agent : null;
        pressedAt = e.GetPosition(this);
        dragging = false;
        CaptureMouse();
    }

    // The window follows the mouse itself. DragMove would block in a system loop that a quick click can upset.
    private void OnMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (pressedAt is not { } start) return;
        var moved = e.GetPosition(this) - start;
        dragging |= Math.Abs(moved.X) >= SystemParameters.MinimumHorizontalDragDistance
            || Math.Abs(moved.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (!dragging) return;
        Left += moved.X;
        Top += moved.Y;
    }

    private void OnRelease(object sender, MouseButtonEventArgs e)
    {
        bool click = pressedAt is not null && !dragging;
        ReleaseMouseCapture();
        if (click && pressedAgent is { } agent) WindowFocus.Focus(agent);
    }

    /// <summary>Ends a press however it ends, including when another window takes the mouse.</summary>
    private void OnCaptureLost(object sender, System.Windows.Input.MouseEventArgs e)
    {
        pressedAt = null;
        if (!dragging) return;
        dragging = false;
        UpdateView();
        new OfficeSettings(Left, Top).Save();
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
        Add("Hide office", Hide);

        void Add(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }
    }

    // ---- Position -----------------------------------------------------------------------------------------

    private void RestorePosition()
    {
        var saved = OfficeSettings.Load();
        var desk = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        // Ignore a position left on a monitor that is no longer there.
        if (saved is { Left: { } left, Top: { } top } && desk.Contains(new System.Windows.Point(left + Width / 2, top + Height / 2)))
        {
            (Left, Top) = (left, top);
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
        if (save) new OfficeSettings(Left, Top).Save();
    }

    /// <summary>The office is drawn for the bottom right corner and turned for the others.</summary>
    private void UpdateView()
    {
        var area = WorkArea();
        sim.SetView(new OfficeView(
            FlipX: Left + Width / 2 < area.Left + area.Width / 2,
            FlipY: Top + Height / 2 < area.Top + area.Height / 2));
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
