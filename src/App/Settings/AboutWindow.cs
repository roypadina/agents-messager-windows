using System.Windows;
using System.Windows.Controls;
using PadinaDesign;
using PadinaKit;
using static PadinaDesign.PD;

namespace AgentsMessager.App;

internal sealed class AboutWindow : PDWindow
{
    internal AboutWindow(KitParts kit, Action<string> error)
        : base("About Agents Messager", Build(kit.App, kit.CheckForUpdates, kit.Cards.OpenTip,
            () => kit.Guide.ShowTour(), kit.Cards.Report.Show, uri => PanelParts.Open(uri, error), kit.Updater), 450)
    {
        PanelParts.WindowKeys(this, escape: true);
    }

    internal static FrameworkElement Build(KitApp app, Action check, Action tip, Action guide,
        Action<FeedbackKind> report, Action<Uri> open, Updater? updater = null)
    {
        TextBlock Center(string words, PDFont font, string ink = PDColor.Ink)
        {
            var text = Text(words, font, ink, wrap: true);
            text.TextAlignment = TextAlignment.Center;
            return text;
        }

        PDFlow Row(params UIElement[] buttons) => new PDFlow(7, buttons) { HorizontalAlignment = HorizontalAlignment.Center };

        var updates = new PDButton("Check for Updates…", check, "Look for a newer version");
        var offered = new PDButton("What's New and Install…", check, "Read the changes and install the update");
        var releases = new PDButton("Open releases page…", check, "Open the releases page for the newest version");

        void RefreshUpdate(UpdateState? _)
        {
            var versionReady = updater?.OfferedVersion is not null;
            updates.Visibility = app.CanUpdate && !versionReady ? Visibility.Visible : Visibility.Collapsed;
            offered.Visibility = app.CanUpdate && versionReady ? Visibility.Visible : Visibility.Collapsed;
            releases.Visibility = app.CanUpdate ? Visibility.Collapsed : Visibility.Visible;
        }

        var updateRow = Row(updates, offered, releases);
        if (updater is not null)
        {
            updateRow.Loaded += (_, _) => { updater.Changed += RefreshUpdate; RefreshUpdate(updater.State); };
            updateRow.Unloaded += (_, _) => updater.Changed -= RefreshUpdate;
        }
        RefreshUpdate(null);

        return V(14,
            V(4, new Image { Source = AppIcon.Picture(), Width = 76, Height = 76, HorizontalAlignment = HorizontalAlignment.Center }.Smooth(),
                Center("Agents Messager", PDFont.Sentence).Heading(1),
                Center($"Version {app.Version} ({KitParts.Build}) · Beta", PDFont.Meta, PDColor.SecondaryInk),
                updateRow),
            new PDGroup("", new PDBlock(V(8,
                Center("Made by Roy Padina", PDFont.Title).Heading(2),
                Center("I'm a software engineer from Israel who builds small, focused tools to fix the little annoyances in my own day — then shares them free and open source. If this app saves you time, a coffee on Ko-fi keeps the next one coming. ☕", PDFont.Body),
                Row(new PDButton("Support on Ko-fi ☕", tip, "Open ko-fi.com in the browser", PDButtonKind.Filled),
                    new PDButton("GitHub", () => open(app.Repo), "The source, releases and issues")),
                Row(new PDButton("Agents Messager Guide", guide,
                    "A short tour: pairing, your agents, sessions and how messages from other people's agents are kept safe", PDButtonKind.Plain).Color(Control.ForegroundProperty, PDColor.Accent))))),
            new PDGroup("", new PDBlock(V(8,
                Center("Found a bug, have an idea, or want to help build it?", PDFont.Title).Heading(2),
                Center("Reports, feature requests and pull requests are welcome. Ko\u2011fi supporters go to the front of the queue.",
                    PDFont.Body, PDColor.SecondaryInk),
                Row(new PDButton("Report a Bug…", () => report(FeedbackKind.Bug), "Tell the author what went wrong", small: true),
                    new PDButton("Request a Feature…", () => report(FeedbackKind.Feature), "Tell the author what you miss", small: true),
                    new PDButton("Contribute", () => open(new Uri(app.Repo.AbsoluteUri.TrimEnd('/') + "/blob/main/CONTRIBUTING.md")),
                        "Read how to contribute, on GitHub", small: true))))),
            Center("© Roy Padina · MIT", PDFont.Meta, PDColor.SecondaryInk)).Margin(20, 24, 20, 20);
    }
}
