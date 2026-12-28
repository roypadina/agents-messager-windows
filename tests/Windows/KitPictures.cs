using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgentsMessager.App;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class KitPictures
{
    private static readonly DateTimeOffset Date = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public Task SettingsAboutReportsAndCardsInBothThemes() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var dana = await world.Make("Dana");
        var home = dana.Peer.Home;
        var model = new SettingsModel(dana.Engine, home);
        await model.ReloadApprovals();
        var app = Example(home, hasEndpoint: true);
        WpfHost.Save("kit-settings", () => Settings(model), 540, 1800, explicitLightSuffix: true);
        WpfHost.Save("kit-settings-usage-data", () => Settings(model, hasEndpoint: true), 540, 2000, explicitLightSuffix: true);
        WpfHost.Save("kit-about", () => AboutWindow.Build(app, Nothing, Nothing, Nothing, _ => { }, _ => { }),
            430, 0, explicitLightSuffix: true);
        WpfHost.Save("kit-form-bug", () => Form(app, feature: false), 540, 0, explicitLightSuffix: true);
        WpfHost.Save("kit-form-feature", () => Form(app, feature: true), 540, 0, explicitLightSuffix: true);
        WpfHost.Save("kit-feedback-card", () => Render(typeof(ContactCards), "Feedback", null, app, (Action<FeedbackAnswer>)(_ => { }), 2),
            390, 0, explicitLightSuffix: true);
        WpfHost.Save("kit-support-card", () => Render(typeof(ContactCards), "Support", null, app,
            KitParts.Receipt(24, Date.AddDays(-18), Date), (Action<SupportAnswer>)(_ => { }), Date),
            390, 0, explicitLightSuffix: true);
    });

    internal static FrameworkElement Settings(SettingsModel model, string? output = null, string? message = null, bool hasEndpoint = false)
    {
        var app = Example(model.Home, hasEndpoint);
        var store = new KitStore(null);
        using var updater = new Updater(app, store, new(() => null, _ => Task.CompletedTask, Nothing, action => action(), () => TimeSpan.Zero));
        var usage = new UsageData(app, store, KitParts.Build, () => updater.ForUsageData,
            appSettings: () => UsageFacts.Settings(null, new(), false, false, true));
        return SettingsWindow.Build(model, new SettingsWindow.StartupSetting(() => SignInState.Off, _ => { }, _ => { }),
            updater, usage, Nothing, Nothing, _ => { }, Nothing, pictureOutput: output, pictureMessage: message);
    }

    private static KitApp Example(Home home, bool hasEndpoint) => KitParts.Describe(home) with
    {
        Version = "0.6.1",
        UpdateFeed = null,
        UpdateKey = null,
        FeedbackEndpoint = hasEndpoint ? new Uri("https://example.invalid") : null,
    };

    private static FrameworkElement Form(KitApp app, bool feature)
    {
        var report = new ReportWindow(app, KitParts.Build, () => UsageFacts.Diagnostics(new(2, 4, 0, 0, 0)), supporterNote: KitParts.SupporterNote);
        var body = Render(typeof(ReportWindow), "Form", report, null, false);
        if (feature)
            Elements(body).OfType<RadioButton>().Single(b => AutomationProperties.GetName(b) == "Feature Request").IsChecked = true;
        var fields = Elements(body).OfType<TextBox>().ToDictionary(b => AutomationProperties.GetName(b));
        fields["Title"].Text = feature ? "Filter sessions by connection" : "A closed session stays in the tray panel";
        fields["Details"].Text = feature
            ? "I work with several connections. A filter would help me find their review requests."
            : "I closed the Review requests session. It stayed in the panel until I opened the Connections window.";
        return body;
    }

    // The kit's picture factories are internal. Use them without creating a live tray, popup or report window.
    private static FrameworkElement Render(Type type, string method, object? target, params object?[] args) =>
        (FrameworkElement)type.GetMethod(method, BindingFlags.NonPublic | (target is null ? BindingFlags.Static : BindingFlags.Instance))!
            .Invoke(target, args)!;

    private static IEnumerable<DependencyObject> Elements(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var nested in Elements(child)) yield return nested;
    }

    private static void Nothing() { }
}
