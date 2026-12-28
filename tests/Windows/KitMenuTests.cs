using AgentsMessager.App;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class KitMenuTests
{
    private static readonly WindowActions Actions = new(_ => { }, Nothing, Nothing, Nothing, Nothing);

    [Fact]
    public void StandardMenuAndReleasesFallback()
    {
        string?[] expected =
        [
            "Sessions…", "Connections…", "Add connection…", "Log…", null,
            "Check for Updates…", null, "Settings…", null, "Report a Bug…", "Request a Feature…", null,
            "About Agents Messager", "Agents Messager Guide", "Support on Ko-fi ☕", null, "Quit Agents Messager"
        ];
        Assert.Equal(expected, Menu(Actions, required: false, card: false, offer: false).Select(e => e?.Title));
        var fallback = Menu(Actions, required: true, card: false, offer: false);
        Assert.Equal(["Update Required", "Open releases page…", null, .. expected], fallback.Select(e => e?.Title));
        Assert.False(fallback[0]!.Enabled);
        Assert.False(fallback[8]!.Enabled);
    }

    [Fact]
    public void CardAnswersComeBeforeTheRequiredUpdate()
    {
        var opened = false;
        var menu = Menu(Actions with { CanUpdate = true, CheckForUpdate = () => opened = true }, required: true, card: true, offer: true);
        Assert.Equal([
            "Feedback for Agents Messager", "Report a Bug…", "Request a Feature…", "Not Now", "Don't Ask Again", null,
            "Update Required", "Update Agents Messager…", null,
            "Sessions…", "Connections…", "Add connection…", "Log…", null,
            "Install Update 0.6.1…", null, "Settings…", null, "Report a Bug…", "Request a Feature…", null,
            "About Agents Messager", "Agents Messager Guide", "What's New in Agents Messager", "Support on Ko-fi ☕", null, "Quit Agents Messager"
        ], menu.Select(e => e?.Title));
        menu[7]!.Run!();
        Assert.True(opened);
    }

    internal static PDMenuEntry?[] Menu(WindowActions actions, bool required, bool card, bool offer)
    {
        var app = new KitApp { Name = "Agents Messager", Slug = KitParts.Slug, Repo = new(KitParts.Repository), Version = "0.6.0", DataFolder = "" };
        var report = new ReportWindow(app, KitParts.Build);
        PDMenuEntry[] answers = card
            ? [new("Feedback for Agents Messager", Enabled: false), new("Report a Bug…"), new("Request a Feature…"), new("Not Now"), new("Don't Ask Again")]
            : [];
        return StatusTray.Menu(actions, required, Nothing, answers,
            offer ? new("Install Update 0.6.1…") : new("Check for Updates…", Enabled: false),
            ContactMenu.Entries(report),
            offer ? [new("Agents Messager Guide"), new("What's New in Agents Messager", Key: "New")] : [new("Agents Messager Guide")], Nothing);
    }

    private static void Nothing() { }
}
