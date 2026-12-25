using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AgentDesk.Agents;
using AgentDesk.Art;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;

namespace AgentDesk.Office;

/// <summary>Look and content of the cards that open around the office.</summary>
internal static class Cards
{
    public static readonly Brush Paper = Solid(0xFF242240), Line = Solid(0xFF4B4776), Ink = Solid(0xFFF4F1FA), Soft = Solid(0xFFB4AFD0),
        Good = Solid(0xFF6FD79A), Bad = Solid(0xFFFF8296), Field = Solid(0xFF17152B);

    public static Brush Tint(AgentKind agent) => Solid(agent switch { AgentKind.Codex => 0xFF5AA9FF, AgentKind.Claude => 0xFFFF9558, AgentKind.Ollama => 0xFF6FD8AE, AgentKind.ComfyUI => 0xFFFF7DB8, _ => 0xFFC4C8DA });

    private static Brush Solid(uint c)
    {
        var brush = new SolidColorBrush(Color.FromArgb((byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c));
        brush.Freeze();
        return brush;
    }

    public static Border Frame(UIElement content, double width = double.NaN) => new()
    {
        Background = Paper, BorderBrush = Line, BorderThickness = new(2), Padding = new(14, 11, 14, 12), Width = width, Child = content,
    };

    public static TextBlock Text(string text, Brush? color = null, double size = 13, bool bold = false) => new()
    {
        Text = text, Foreground = color ?? Ink, FontSize = size, FontFamily = new FontFamily("Segoe UI"),
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap,
    };

    public static string Duration(TimeSpan t) =>
        t.TotalMinutes < 1 ? "under a minute" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes} min";

    // ---- Hover --------------------------------------------------------------------------------------------

    public static UIElement Hover(AgentKind agent, AgentStatus status, string? branch, CheckResult? check, DateTime now)
    {
        var panel = new StackPanel();
        string state = status.State switch
        {
            AgentState.Waiting => "needs you",
            AgentState.Busy => "working",
            AgentState.Done => "done",
            AgentState.Limited => "usage limit reached",
            _ => "idle",
        };
        var title = Text("", size: 14, bold: true);
        title.Inlines.Add(new Run(agent.ToString()) { Foreground = Tint(agent) });
        title.Inlines.Add(new Run("  " + state));
        panel.Children.Add(title);
        if (status.Detail is { } detail) Row(status.State == AgentState.Waiting ? "Reason" : "Doing", detail);
        if (status.Project is { } project) Row("Project", project);
        if (status.Model is { } model) Row("Model", model);
        if (status.Cloud) Row("Runs", "in the cloud");
        if (branch is not null) Row("Branch", branch);
        if (status.TaskSince is { } since) Row("This task", Duration(now - since));
        if (status.ResetsAt is { } reset) Row("Back at", OfficeSim.Clock(reset));
        if (status.WaitMinutes > 0) Row("Waiting", Duration(TimeSpan.FromMinutes(status.WaitMinutes)));
        if (status.QuietMinutes > 0) Row("No news for", Duration(TimeSpan.FromMinutes(status.QuietMinutes)), Bad);
        if (status.Sessions > 1) Row("Sessions", status.Sessions.ToString());
        if (check is not null) Row(check.Ci ? "Last CI" : "Last tests", check.Passed ? "passed" : "failed", check.Passed ? Good : Bad);
        return Frame(panel);

        void Row(string label, string value, Brush? color = null)
        {
            var line = Text("", size: 12.5);
            line.MaxWidth = 300;
            line.Margin = new(0, 3, 0, 0);
            line.Inlines.Add(new Run(label + "  ") { Foreground = Soft });
            line.Inlines.Add(new Run(value) { Foreground = color ?? Ink });
            panel.Children.Add(line);
        }
    }

    // ---- Recap --------------------------------------------------------------------------------------------

    public static UIElement Today(Recap recap)
    {
        var grid = new Grid();
        string[] heads = ["Today", "Tasks", "Working", "Tests", "Needed you"];
        for (int c = 0; c < heads.Length; c++)
        {
            grid.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            Cell(0, c, Text(heads[c], c == 0 ? Ink : Soft, c == 0 ? 14 : 12, c == 0));
        }
        int row = 1;
        foreach (var agent in Enum.GetValues<AgentKind>())
        {
            var day = recap[agent];
            Cell(row, 0, Text(agent.ToString(), Tint(agent), bold: true));
            Cell(row, 1, Text(day.Tasks.ToString()));
            Cell(row, 2, Text(day.WorkSeconds < 1 ? "–" : Duration(TimeSpan.FromSeconds(day.WorkSeconds))));
            var tests = Text(day.ChecksPassed + day.ChecksFailed == 0 ? "–" : "");
            if (day.ChecksPassed > 0) tests.Inlines.Add(new Run($"{day.ChecksPassed} passed ") { Foreground = Good });
            if (day.ChecksFailed > 0) tests.Inlines.Add(new Run($"{day.ChecksFailed} failed") { Foreground = Bad });
            Cell(row, 3, tests);
            Cell(row, 4, Text(day.TimesNeeded == 0 ? "–" : day.TimesNeeded == 1 ? "once" : day.TimesNeeded + " times"));
            row++;
        }
        return Frame(grid);

        void Cell(int r, int c, UIElement content)
        {
            while (grid.RowDefinitions.Count <= r) grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
            var box = new Border { Child = content, Padding = new(c == 0 ? 0 : 18, r == 0 ? 0 : 6, 0, 0) };
            Grid.SetRow(box, r);
            Grid.SetColumn(box, c);
            grid.Children.Add(box);
        }
    }

    // ---- Buttons ------------------------------------------------------------------------------------------

    // The Windows look turns a button pale blue under the mouse, which hides light text.
    private static readonly ControlTemplate Flat = FlatTemplate();

    private static ControlTemplate FlatTemplate()
    {
        var box = new FrameworkElementFactory(typeof(Border), "box");
        box.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BackgroundProperty));
        box.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderBrushProperty));
        box.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(System.Windows.Controls.Control.BorderThicknessProperty));
        var label = new FrameworkElementFactory(typeof(ContentPresenter));
        label.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(System.Windows.Controls.Control.PaddingProperty));
        box.AppendChild(label);
        var template = new ControlTemplate(typeof(System.Windows.Controls.Button)) { VisualTree = box };
        Add(UIElement.IsMouseOverProperty, 0.85);
        Add(System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty, 0.6);
        return template;

        void Add(DependencyProperty when, double opacity)
        {
            var trigger = new Trigger { Property = when, Value = true };
            trigger.Setters.Add(new Setter(UIElement.OpacityProperty, opacity, "box"));
            template.Triggers.Add(trigger);
        }
    }

    public static System.Windows.Controls.Button Button(string text, Brush color, Action click)
    {
        var button = new System.Windows.Controls.Button
        {
            Content = text, Padding = new(14, 5, 14, 6), Margin = new(0, 0, 8, 0), FontSize = 13, FontFamily = new FontFamily("Segoe UI"),
            Foreground = color == Paper ? Ink : Solid(0xFF16142A), Background = color, BorderBrush = color == Paper ? Line : color, BorderThickness = new(2),
            Cursor = System.Windows.Input.Cursors.Hand, Focusable = false, FontWeight = FontWeights.SemiBold, Template = Flat,
        };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>Ignores clicks without greying the window out.</summary>
    public static void Lock(Window window, bool on) => ((UIElement)window.Content).IsHitTestVisible = !on;

    /// <summary>Shows a result in colour. After a success the window closes by itself, once there was time to read it.</summary>
    public static async void Finish(Window window, TextBlock note, string text, bool good)
    {
        (note.Text, note.Foreground, note.FontWeight) = (text, good ? Good : Bad, FontWeights.SemiBold);
        if (!good) return;
        Lock(window, true);
        await Task.Delay(1300);
        window.Close();
    }

    public static StackPanel Buttons(params UIElement[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 11, 0, 0) };
        foreach (var b in buttons) row.Children.Add(b);
        return row;
    }
}
