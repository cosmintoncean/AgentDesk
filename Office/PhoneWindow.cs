using System.Windows;
using System.Windows.Controls;

namespace AgentDesk.Office;

/// <summary>Turns phone alerts on or off. Nothing is sent before the user presses a button here.</summary>
internal sealed class PhoneWindow : Window
{
    public PhoneWindow(OfficeSettings settings)
    {
        Title = "Phone alerts";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Background = Cards.Paper;

        var address = new System.Windows.Controls.TextBox
        {
            Text = settings.PhoneAddress ?? PhoneAlerts.NewAddress(), Margin = new(0, 8, 0, 0), Padding = new(7, 5, 7, 5),
            Background = Cards.Field, Foreground = Cards.Ink, BorderBrush = Cards.Line, CaretBrush = Cards.Ink, FontSize = 13,
        };
        var note = Cards.Text(settings.PhoneAddress is null ? "Phone alerts are off." : "Phone alerts are on.", Cards.Soft);
        note.Margin = new(0, 9, 0, 0);
        var panel = new StackPanel { Width = 440, Margin = new(18) };
        panel.Children.Add(Cards.Text("Get a message on your phone when an agent needs you, or finishes a long task, and this PC has not been touched for 3 minutes."));
        var steps = Cards.Text("1. Install the free ntfy app on your phone.\n2. In the app, subscribe to the address below.\n3. Send a test, then turn alerts on.");
        steps.Margin = new(0, 9, 0, 0);
        panel.Children.Add(steps);
        panel.Children.Add(address);
        var privacy = Cards.Text("Messages go through that server and only say which agent needs you. Anyone who knows the address can read them, so keep the random part.", Cards.Soft, 12);
        privacy.Margin = new(0, 6, 0, 0);
        panel.Children.Add(privacy);
        panel.Children.Add(note);
        panel.Children.Add(Cards.Buttons(
            Cards.Button("Send a test", Cards.Paper, async () =>
            {
                note.Text = "Sending…";
                note.Text = await PhoneAlerts.Send(address.Text.Trim(), "Agent Desk test: phone alerts work.") ?? "Test sent. Check your phone.";
            }),
            Cards.Button("Turn on", Cards.Good, () =>
            {
                string text = address.Text.Trim();
                if (!PhoneAlerts.IsValid(text)) { Cards.Finish(this, note, "The address must start with https:// and end with a topic name.", false); return; }
                settings.PhoneAddress = text;
                settings.Save();
                Cards.Finish(this, note, "Phone alerts are on.", true);
            }),
            Cards.Button("Turn off", Cards.Paper, () =>
            {
                settings.PhoneAddress = null;
                settings.Save();
                Cards.Finish(this, note, "Phone alerts are off.", true);
            })));
        Content = panel;
    }
}
