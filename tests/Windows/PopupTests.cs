using System.Collections.Immutable;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using AgentsMessager.App;
using PadinaDesign;

namespace AgentsMessager.Tests;

public sealed class PopupTests
{
    [Fact]
    public Task SnoozeMenusRespectTheClickGuard() => WpfHost.Run(() =>
    {
        var request = new ApprovalRequest("request", "session", "thread", "claude", "Review agent",
            @"C:\Projects\Reports", "chat", "Review requests", "Dana", true, DateTimeOffset.UnixEpoch, null);
        var accepted = false;
        var hidden = false;
        var decided = false;
        var durations = new List<TimeSpan>();
        void Hide() => hidden = true;
        var card = PopupCards.Approval(request, 0, _ => decided = true, () => { }, Hide, durations.Add);
        var buttons = card.Buttons.Select(b => PopupQueue.Guard(b, () => accepted)).ToArray();
        var later = buttons.Single(b => b.Text == "Later").Items!;
        var allowFor = buttons.Single(b => b.Text == "Allow for…").Items!;
        Assert.Equal(["15 minutes", "1 hour", "4 hours", "Hide"], later.Select(i => i!.Title));
        foreach (var entry in later) entry!.Run!();
        allowFor[0]!.Run!();
        buttons[0].Run!();
        Assert.Empty(durations);
        Assert.False(hidden);
        Assert.False(decided);

        accepted = true;
        foreach (var entry in later) entry!.Run!();
        Assert.Equal([TimeSpan.FromMinutes(15), TimeSpan.FromHours(1), TimeSpan.FromHours(4)], durations);
        Assert.True(hidden);
        Assert.False(decided);
        allowFor[0]!.Run!();
        Assert.True(decided);
    });

    [Fact]
    public Task AnApprovalKeepsItsSpotThroughBothStepsAndRedraws() => WpfHost.Run(async () =>
    {
        await using var world = new PanelWorld();
        var dana = await world.PersonNamed("Dana");
        var approvals = typeof(AppModel).GetProperty(nameof(AppModel.Approvals))!;
        var offscreen = typeof(PDPopup).GetProperty("Offscreen", BindingFlags.Static | BindingFlags.NonPublic)!;
        var content = typeof(PDPopup).GetField("_said", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var spot = typeof(PDPopup).GetField("_spot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        PDPopup? shown = null;
        Action<PDPopup, FrameworkElement, Rect> place = (popup, _, _) => shown = popup;
        offscreen.SetValue(null, (new Rect(0, 0, 1024, 768), place));

        try
        {
            var first = new ApprovalRequest("first", "session", "thread", "claude", "Review agent",
                @"C:\Projects\Reports", "chat", "Review requests", "Noam", true, DateTimeOffset.UnixEpoch, null, Person: "person");
            var second = first with { Id = "second", Name = "Notes agent" };
            approvals.SetValue(dana.Model, ImmutableList.Create(first, second));
            using var queue = new PopupQueue(dana.Model, new PopupModel(dana.Engine, _ => { }), _ => { }, () => { }, _ => { });
            var start = Assert.IsType<PDPopup>(shown);
            var originalSpot = Assert.IsType<PDPopupSpot>(spot.GetValue(start));
            var startCard = Assert.IsType<PDPopupContent>(content.GetValue(start));
            startCard.Sign.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            await Task.Delay(TimeSpan.FromMilliseconds(750), TestContext.Current.CancellationToken);
            startCard.Buttons.Single(b => b.Text == "Every agent…").Items![0]!.Run!();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var wide = Assert.IsType<PDPopup>(shown);
            Assert.NotSame(start, wide);
            Assert.Equal("Allow every agent on this PC?", Assert.IsType<PDPopupContent>(content.GetValue(wide)).Title);
            Assert.Same(originalSpot, spot.GetValue(wide));

            approvals.SetValue(dana.Model, ImmutableList.Create(first with { Name = "Renamed review agent" }, second));
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var redraw = Assert.IsType<PDPopup>(shown);
            Assert.NotSame(wide, redraw);
            Assert.Same(originalSpot, spot.GetValue(redraw));

            dana.Model.HideApproval(first.Id);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var reading = Assert.IsType<PDPopup>(shown);
            Assert.NotSame(originalSpot, spot.GetValue(reading));

            // The older one is back from its snooze: it waits behind the card on the screen.
            typeof(AppModel).GetProperty(nameof(AppModel.HiddenApprovals))!.SetValue(dana.Model, ImmutableHashSet<string>.Empty);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Same(reading, shown);

            queue.ReviewApprovals();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            Assert.Same(originalSpot, spot.GetValue(Assert.IsType<PDPopup>(shown)));
        }
        finally { offscreen.SetValue(null, null); }
    });

    [Fact]
    public Task SnoozePictures() => WpfHost.Run(async () =>
    {
        await using var world = new PanelWorld();
        var (dana, _, _, request) = await world.Fixture();
        var popup = new PopupModel(dana.Engine, _ => { }) { Schedule = (_, _) => { } };
        await popup.Show(request);
        var item = popup.Current!;
        var snooze = PopupCards.Session(popup, item).Buttons.Single(b => b.Text == "Snooze");
        Assert.Equal(["15 minutes", "1 hour", "4 hours"], snooze.Items!.Select(i => i!.Title));
        WpfHost.Save("popup-snooze-single", () => PDPopup.MakeContent(PopupCards.Session(popup, item)), 468, 0, explicitLightSuffix: true);
        WpfHost.Save("popup-snooze-group", Group, 468, 0, explicitLightSuffix: true);

        FrameworkElement Group() => PDPopupGroup.MakeContent("Sessions",
        [
            Row("Noam wants to start a session", item.Title),
            Row("No agent is listening", "Dana wrote in “Review requests”"),
        ]);

        PDPopupGroupRow Row(string title, string detail)
        {
            var button = new PDButton(snooze.Text, () => { }, snooze.Tip!, snooze.Kind, small: true, glyph: snooze.Glyph, menu: true)
                { HorizontalAlignment = HorizontalAlignment.Left };
            return new(new PDSign(PDMark.Bubble, PDGlyph.Chat, 26), title, "", StartsOpen: true)
                { Body = PD.V(6, PD.Said(detail, PDFont.Meta, PDColor.SecondaryInk), button) };
        }
    });
}
