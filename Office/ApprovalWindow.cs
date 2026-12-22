using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AgentDesk.Agents;

namespace AgentDesk.Office;

/// <summary>Open approvals, one card each, beside the office. It never takes the keyboard.</summary>
internal sealed class ApprovalWindow : Window
{
    // Someone clicking elsewhere when a card appears must not approve anything by accident.
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(700);
    private readonly StackPanel stack = new();
    private readonly Dictionary<PendingApproval, UIElement> cards = [];

    public ApprovalWindow()
    {
        Title = "Agent Desk approval";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = null;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        UseLayoutRounding = true;
        Content = stack;
    }

    public void Add(PendingApproval approval)
    {
        if (approval.Answer.IsCompleted) return;
        var ask = approval.Ask;
        var panel = new StackPanel();
        panel.Children.Add(Cards.Text($"{ask.Agent} wants to use {ask.Tool}", Cards.Tint(ask.Agent), 14, true));
        if (ask.Project is not null) panel.Children.Add(Cards.Text("in " + ask.Project, Cards.Soft, 12));
        var detail = Cards.Text(ask.Summary.Length == 0 ? "(no details given)" : ask.Summary, size: 12.5);
        detail.FontFamily = new System.Windows.Media.FontFamily("Consolas");
        panel.Children.Add(new Border
        {
            Background = Cards.Field, Margin = new(0, 9, 0, 0), Padding = new(9, 7, 9, 7),
            Child = new ScrollViewer { Content = detail, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
        });
        var buttons = Cards.Buttons(
            Cards.Button("Allow once", Cards.Good, () => approval.Resolve(true)),
            Cards.Button("Deny", Cards.Bad, () => approval.Resolve(false)),
            Cards.Button("Answer in terminal", Cards.Paper, () => approval.Resolve(null)));
        panel.Children.Add(buttons);
        cards[approval] = Cards.Frame(panel, 430);
        stack.Children.Add(cards[approval]);
        Show();
        // Every card waits again, since a new one can push the others from under the mouse.
        Pause();
    }

    private DispatcherTimer? pause;

    private void Pause()
    {
        pause?.Stop();
        stack.IsHitTestVisible = false;
        stack.Opacity = .75;
        pause = new DispatcherTimer { Interval = Settle };
        pause.Tick += (_, _) => { pause.Stop(); stack.IsHitTestVisible = true; stack.Opacity = 1; };
        pause.Start();
    }

    public void Remove(PendingApproval approval)
    {
        if (!cards.Remove(approval, out var card)) return;
        stack.Children.Remove(card);
        if (cards.Count == 0) Hide(); else Pause();
    }

    /// <summary>Sits above the office, or below it when there is no room.</summary>
    public void Place(Rect office, Rect area)
    {
        if (!IsVisible) return;
        Left = Math.Clamp(office.Left + (office.Width - ActualWidth) / 2, area.Left, Math.Max(area.Left, area.Right - ActualWidth));
        double above = office.Top - ActualHeight + 30;
        Top = above >= area.Top ? above : Math.Clamp(office.Bottom - 30, area.Top, Math.Max(area.Top, area.Bottom - ActualHeight));
    }
}
