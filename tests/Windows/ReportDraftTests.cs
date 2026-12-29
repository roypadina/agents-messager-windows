using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using AgentsMessager.App;
using PadinaKit;

namespace AgentsMessager.Tests;

/// <summary>The kit keeps the report that is not sent; here: this app asks for it, in its own data folder.</summary>
public sealed class ReportDraftTests
{
    [Fact]
    public Task ATypedReportIsBackAfterACrashUntilItIsCleared() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var dana = await world.Make("Dana");
        var settings = new SettingsModel(dana.Engine, dana.Peer.Home);
        var start = new SignInStart("Agents Messager", @"C:\Apps\Example.exe", StartOptions.Background);
        var file = dana.Peer.Home.File("report-draft.json");
        using var first = new KitParts(Application.Current, dana.Model, settings, start, () => false, () => false, () => false, () => { });
        var form = Form(first);
        Field(form, "Title").Text = "The number stays at zero";
        Field(form, "Details").Text = "שלום 👋\nsecond line";
        Elements(form).OfType<CheckBox>().Single().IsChecked = false;
        await Until(() => File.Exists(file));

        // The first one has not ended: a crash.
        using (var next = new KitParts(Application.Current, dana.Model, settings, start, () => false, () => false, () => false, () => { }))
        {
            Assert.Equal((FeedbackKind.Bug, "The number stays at zero", "שלום 👋\nsecond line", false), next.Cards.Report.Draft);
            var again = Form(next);
            Field(again, "Title").Text = Field(again, "Details").Text = "";
            await Until(() => !File.Exists(file));
        }
    });

    private static FrameworkElement Form(KitParts kit) => (FrameworkElement)typeof(ReportWindow)
        .GetMethod("Form", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(kit.Cards.Report, [null, false])!;

    private static TextBox Field(FrameworkElement form, string name) =>
        Elements(form).OfType<TextBox>().Single(box => AutomationProperties.GetName(box) == name);

    private static IEnumerable<DependencyObject> Elements(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(Elements).Prepend(root);

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; !done(); i++)
        {
            Assert.True(i < 200, "the draft file did not follow");
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }
    }
}
