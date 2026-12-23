using System.Windows;
using System.Windows.Controls;
using AgentDesk.Agents;

namespace AgentDesk.Office;

/// <summary>Connects Claude sessions that run in the cloud. Nothing is read or sent before the user turns it on.</summary>
internal sealed class CloudWindow : Window
{
    private const string BadAddress = "The address must start with https:// and end with a long topic name.";

    public CloudWindow(OfficeSettings settings, CloudSessions cloud)
    {
        Title = "Claude cloud sessions";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Background = Cards.Paper;

        var address = new System.Windows.Controls.TextBox
        {
            Text = settings.CloudAddress ?? CloudSessions.NewAddress(), Margin = new(0, 8, 0, 0), Padding = new(7, 5, 7, 5),
            Background = Cards.Field, Foreground = Cards.Ink, BorderBrush = Cards.Line, CaretBrush = Cards.Ink, FontSize = 13,
        };
        var note = Cards.Text(settings.CloudAddress is null ? "Cloud sessions are off." : "Cloud sessions are on.", Cards.Soft);
        note.Margin = new(0, 9, 0, 0);
        var panel = new StackPanel { Width = 470, Margin = new(18) };
        panel.Children.Add(Cards.Text("Show Claude at its desk while it works in the cloud, not on this PC."));
        var steps = Cards.Text("1. Copy the setup script, then turn this on.\n2. On claude.ai/code, edit your cloud environment. Allow the domain of the address below and paste the script as the setup script.\n3. Sessions you start from then on report to the office.\n\nIs your environment set up already? Then paste its address here.");
        steps.Margin = new(0, 9, 0, 0);
        panel.Children.Add(steps);
        panel.Children.Add(address);
        var privacy = Cards.Text("Reports go through that server. They say that a session works, waits or stops, and with which kind of tool. They never hold your text, code or project name. Anyone who knows the address can read them, so keep the random part. The free ntfy server limits messages, so some can go missing.", Cards.Soft, 12);
        privacy.Margin = new(0, 6, 0, 0);
        panel.Children.Add(privacy);
        panel.Children.Add(note);
        panel.Children.Add(Cards.Buttons(
            Cards.Button("Copy setup script", Cards.Paper, () =>
            {
                if (Address() is not { } text) return;
                try { System.Windows.Clipboard.SetText(CloudSessions.SetupScript(text)); (note.Text, note.Foreground) = ("Setup script copied.", Cards.Good); }
                catch (System.Runtime.InteropServices.ExternalException) { note.Text = "The clipboard is in use. Try again."; }
            }),
            Cards.Button("Turn on", Cards.Good, async () =>
            {
                if (Address() is not { } text) return;
                Cards.Lock(this, true);
                (note.Text, note.Foreground) = ("Connecting…", Cards.Ink);
                string? problem = await CloudSessions.Test(text);
                Cards.Lock(this, false);
                if (problem is null) Set(text, "Connected. Cloud sessions are on.");
                else Cards.Finish(this, note, problem, false);
            }),
            Cards.Button("Turn off", Cards.Paper, () => Set(null, "Cloud sessions are off."))));
        Content = panel;

        string? Address()
        {
            string text = address.Text.Trim();
            if (CloudSessions.IsValid(text)) return text;
            Cards.Finish(this, note, BadAddress, false);
            return null;
        }
        void Set(string? to, string text)
        {
            settings.CloudAddress = to;
            settings.Save();
            cloud.Follow(to);
            Cards.Finish(this, note, text, true);
        }
    }
}
