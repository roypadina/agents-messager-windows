using System.Reflection;
using System.Windows;
using AgentsMessager.App;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class GuidePictures
{
    public static TheoryData<int> Pages => new(Enumerable.Range(0, GuidePages.Tour.Count));

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Page(int index) => WpfHost.Run(() => WpfHost.Save("guide-" + GuidePages.Tour[index].Id,
        () => PDWindow.Frame(PDWindowBar.Plain("Agents Messager Guide"), View(GuidePages.Tour, index, news: false)), 560, 0));

    [Fact]
    public Task UpdateNotices() => WpfHost.Run(() => WpfHost.Save("guide-update-notices",
        () => PDWindow.Frame(PDWindowBar.Plain("What's New"), View(GuidePages.News, 0, news: true)), 560, 0,
        explicitLightSuffix: true));

    [Fact]
    public Task NotificationHistory() => WpfHost.Run(() => WpfHost.Save("guide-notification-history",
        () => PDWindow.Frame(PDWindowBar.Plain("What's New"), View(GuidePages.News, 1, news: true)), 560, 0,
        explicitLightSuffix: true));

    [Fact]
    public Task FirstWindow() => WpfHost.Run(() =>
    {
        var usage = FirstRunUsage();
        WpfHost.Save("kit-name-prompt", () => PDWindow.Frame(PDWindowBar.Plain("Agents Messager"), NamePrompt.Content(
            PanelParts.Entry("Your name", "", _ => { }, "Your name"),
            new PDButton("Continue", () => { }, "Save the name (Enter)", PDButtonKind.Filled) { IsEnabled = false, IsDefault = true },
            firstStart: true, scrolls: true, usage: usage)), 440, 0);
    });

    internal static UsageData FirstRunUsage()
    {
        var app = new KitApp
        {
            Name = "Agents Messager", Slug = KitParts.Slug, Version = "0.6.1", DataFolder = "",
            Repo = new(KitParts.Repository), FeedbackEndpoint = new("https://relay.invalid/"),
        };
        return new UsageData(app, new KitStore(null), KitParts.Build, () => new(null, false, false), KitApps.UninstallKeys);
    }

    // The kit's view is internal. Use it here so screenshots include the copy, dots and navigation.
    private static FrameworkElement View(IReadOnlyList<GuidePage> pages, int index, bool news)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var kit = typeof(Guide).Assembly;
        var labelType = kit.GetType("PadinaKit.GuideLabel", throwOnError: true)!;
        var labels = Array.CreateInstance(labelType, pages.Count);
        for (var i = 0; i < labels.Length; i++)
            labels.SetValue(Activator.CreateInstance(labelType, any, null, [null, null], null), i);
        var viewType = kit.GetType("PadinaKit.GuideView", throwOnError: true)!;
        return (FrameworkElement)Activator.CreateInstance(viewType, any, null,
            ["Agents Messager", pages, labels, index, news, (Action)(() => { }), (Action<string>)(_ => { }), null], null)!;
    }
}
