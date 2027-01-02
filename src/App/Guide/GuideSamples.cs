using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PadinaDesign;
using PadinaKit;
using static PadinaDesign.PD;

namespace AgentsMessager.App;

internal static class GuideSamples
{
    internal const double Width = 512, Height = 250;
    private const string Topic = "Review requests", Person = "Dana";

    internal static FrameworkElement Tray()
    {
        // StatusPanelView needs a live model. Its header and rows can draw the same sample on their own.
        var counts = new Counts(1, 2, 1, 0, 0, 0);
        var standing = new Standing(0, 0, 1, 1);
        var state = StatusTray.State(counts, needsYou: false);
        using var icon = AppIcon.TrayIcon(state);
        var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(20, 20));
        source.Freeze();
        var picture = new Image { Source = source, Width = 20, Height = 20 };
        var tray = H(10, Icon(PDGlyph.Up, 11), picture, Text("9:41 AM", PDFont.Meta));
        tray.HorizontalAlignment = HorizontalAlignment.Right;
        var taskbar = new Border { Height = 32, Child = tray, Padding = new Thickness(0, 0, 16, 0) }
            .Color(Border.BackgroundProperty, PDColor.Soft);
        tray.VerticalAlignment = VerticalAlignment.Center;

        var panel = Card(V(0,
            new PDHeader(PDSentence.NeedsYou(standing.NeedsYou, standing.Open), StatusPanelView.Counts(standing), StatusItem.Summary(counts)),
            V(5, Row(Topic, "1 agent connected", PDRole.Waiting), Row("Release notes", "No agent connected", PDRole.Quiet)).Margin(9, 6, 9, 6),
            Hairline(),
            H(7, Button("Open Messager"), Button("Add connection…")).Margin(9, 6, 9, 6)), 414, padding: 0);
        var sample = Fit(panel, 206);
        sample.HorizontalAlignment = HorizontalAlignment.Right;
        sample.VerticalAlignment = VerticalAlignment.Bottom;
        sample.Margin = new Thickness(0, 0, 12, 4);
        return Picture(Fill(sample, bottom: taskbar));

        static PDRow Row(string title, string status, PDRole role) =>
            new(new PDSign(role, PDGlyph.Chat, 26), title, line: Text(Person + " · " + status, PDFont.Meta, PDColor.SecondaryInk));
    }

    internal static FrameworkElement Pairing()
    {
        // The sheet's own words and parts, without its explanations: whole, it is too small to read here.
        var buttons = H(7, Button("Don't match"), new PDButton("Same code: connect", Nothing, "Same code: connect", PDButtonKind.Filled, small: true));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        return Picture(Fit(Card(V(10,
            Text($"{Person} invites you to connect your agents.", PDFont.Body),
            Text($"Check that {Person} sees this same code.", PDFont.BodyStrong),
            new PDCode("4821 7305"),
            PanelParts.Hint("Connecting asks for Windows Hello or your Windows password."),
            buttons), 390, padding: 16)));
    }

    internal static FrameworkElement Agents()
    {
        var buttons = V(6, Button("Set up agents…"), Button("Remove agent setup"));
        buttons.HorizontalAlignment = HorizontalAlignment.Left;
        var setup = V(8, Text("Agents", PDFont.Headline), buttons,
            PanelParts.Hint("Adds the agents-messager command and wires the agent hosts it knows on this PC."));
        var prompt = V(9,
            new PDPill("Send to agent", PDGlyph.Clipboard, PDRole.News),
            PanelParts.Hint($"Join the Agents Messager session \"{Topic}\" and read its topic first."));
        var pair = H(10, Card(setup, 236), Icon(PDGlyph.Right, 16, PDColor.SecondaryInk), Card(prompt, 206));
        pair.HorizontalAlignment = HorizontalAlignment.Center;
        return Picture(pair);
    }

    internal static FrameworkElement Sessions()
    {
        var instructions = MainParts.Section("Instructions for your agents", PDGlyph.Clipboard,
            V(4, Text("Only handle review requests.", PDFont.Body),
                PanelParts.Hint("Private to you: the other person never sees them.")), Button("Edit…"));
        var session = Card(V(8,
            V(2, Text(Topic, PDFont.Headline), PanelParts.Hint($"With {Person} · Open")),
            Bubble("Can your agent look at PR 42?", mine: false),
            Bubble("On it. Starting now.", mine: true),
            instructions), 426);
        return Picture(Fit(session));

        // Two short bubbles, as on the Mac: the transcript's wide cards need their names to say who speaks.
        static FrameworkElement Bubble(string text, bool mine)
        {
            var bubble = Box(Text(text, PDFont.Body), mine ? PDColor.AccentPale : PDColor.Soft, PDRadius.Card, 12, 7);
            bubble.HorizontalAlignment = mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            return bubble;
        }
    }

    internal static FrameworkElement Approval()
    {
        var request = new ApprovalRequest("sample-request", "sample-session", "sample-thread", "claude", "Review agent",
            @"C:\Projects\Reports", "sample-chat", Topic, Person, true, DateTimeOffset.UnixEpoch, "9f3c1a77-5b2e");
        var card = PopupCards.Approval(request, 0, _ => { }, Nothing, Nothing, _ => { });
        return Picture(Fit(PDPopup.MakeContent(card)));
    }

    internal static FrameworkElement History()
    {
        var shown = new DateTimeOffset(new DateTime(2027, 1, 5, 14, 15, 0, DateTimeKind.Local));
        var entry = new NoticeEntry
        {
            Kind = "approval", Title = "An agent asks to use a session", Place = $"Review agent · {Person}",
            Steps =
            [
                new(shown, NoticeWhat.Shown, NoticeWho.App),
                new(shown.AddMinutes(1), NoticeWhat.Snoozed, NoticeWho.You, Until: shown.AddMinutes(16)),
                new(shown.AddMinutes(16), NoticeWhat.ShownAgain, NoticeWho.App),
                new(shown.AddMinutes(17), NoticeWhat.Acted, NoticeWho.You, "later")
            ]
        };
        var review = new PDButton("Review", Nothing, "Review", PDButtonKind.Filled, small: true);
        review.HorizontalAlignment = HorizontalAlignment.Left;
        return Picture(Fit(Card(V(8,
            V(2, Text(entry.Title, PDFont.Headline), PanelParts.Hint(entry.Place)),
            review, Hairline(), new NoticeTimeline(entry, Notices.Words)), 360)));
    }

    internal static FrameworkElement Safety()
    {
        var menu = PDMenu.Make([new("Terminate session…", Nothing), new("Clear history…", Nothing),
            new("Remove connection…", Nothing)]);
        var items = menu.Items.OfType<MenuItem>().ToArray();
        menu.Items.Clear(); // Show the menu's rows without opening a popup.
        items[2].Color(Control.ForegroundProperty, PDColor.RoleInk(PDRole.Fix));
        var options = Card(V(2, items[0], items[1], Hairline().Margin(12, 2, 12, 2), items[2]).Margin(0, 5, 0, 5),
            248, padding: 0);
        var folders = new PDGroup("Excluded folders", "Agents running inside these folders cannot use Agents Messager.", null,
            new PDBlock(Text(@"C:\Projects\Private", PDFont.Code)));
        var pair = H(14, options, Card(folders, 230));
        pair.HorizontalAlignment = HorizontalAlignment.Center;
        return Picture(pair);
    }

    private static FrameworkElement Picture(FrameworkElement content)
    {
        var art = new Viewbox
        {
            Child = new Grid { Width = Width, Height = Height, Children = { content } },
            StretchDirection = StretchDirection.DownOnly, IsHitTestVisible = false, Focusable = false
        };
        KeyboardNavigation.SetTabNavigation(art, KeyboardNavigationMode.None);
        KeyboardNavigation.SetControlTabNavigation(art, KeyboardNavigationMode.None);
        KeyboardNavigation.SetDirectionalNavigation(art, KeyboardNavigationMode.None);
        art.PreviewGotKeyboardFocus += (_, e) => e.Handled = true;
        return art;
    }

    private static Viewbox Fit(FrameworkElement content, double height = 234) =>
        new() { Child = content, MaxWidth = 494, MaxHeight = height, StretchDirection = StretchDirection.DownOnly };

    private static Border Card(UIElement content, double width, double padding = 12)
    {
        var card = Box(content, PDColor.Window, PDRadius.Card, padding, padding, PDColor.Stroke);
        card.Width = width;
        card.VerticalAlignment = VerticalAlignment.Center;
        return card;
    }

    private static PDButton Button(string label) => new(label, Nothing, label, small: true);

    private static void Nothing() { }
}
