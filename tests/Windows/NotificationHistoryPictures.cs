using System.IO;
using AgentsMessager.App;
using PadinaDesign;
using PadinaKit;
using RequestState = AgentsMessager.App.HistoryAvailability.RequestState;
using HistorySession = AgentsMessager.App.HistoryAvailability.SessionState;

namespace AgentsMessager.Tests;

public sealed class NotificationHistoryPictures
{
    [Fact]
    public Task HistoryInLightDarkAndAt150Percent() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var (dana, _, chat, _) = await world.Fixture();
        var at = DateTimeOffset.Now;
        var history = new NoticeHistory(null);
        var waiting = new NoticeEntry
        {
            Kind = "approval", Title = "An agent asks to use a session", Place = "Review agent · Noam",
            Refs = new Dictionary<string, string> { ["chat"] = chat, ["request"] = "fixture-request" },
            Steps = [new(at.AddMinutes(-20), NoticeWhat.Shown, NoticeWho.App), new(at.AddMinutes(-10), NoticeWhat.Acted, NoticeWho.You, "later"),
                new(at.AddMinutes(-3), NoticeWhat.ShownAgain, NoticeWho.App)]
        };
        var longEntry = new NoticeEntry
        {
            Kind = "session", Title = "No agent is listening",
            Place = "Alexandra Constantinopoulou-Montgomery · Check the print-ready files for the winter catalog before Friday afternoon",
            Refs = new Dictionary<string, string> { ["chat"] = chat },
            Steps = [new(at.AddHours(-5), NoticeWhat.Shown, NoticeWho.App), new(at.AddHours(-4), NoticeWhat.Snoozed, NoticeWho.You, Until: at.AddHours(-3)),
                new(at.AddHours(-3), NoticeWhat.ShownAgain, NoticeWho.App), new(at.AddHours(-2), NoticeWhat.Acted, NoticeWho.You, "agentPrompt"),
                new(at.AddHours(-1), NoticeWhat.Acted, NoticeWho.You, "copied"), new(at.AddMinutes(-25), NoticeWhat.Acted, NoticeWho.You, "opened")]
        };
        var hebrew = longEntry with
        {
            Id = Guid.NewGuid(), Title = "New session", Place = "דנה לוי · ייבוא קטלוג הזרעים לפני הסתיו",
            Steps = [new(at.AddDays(-1), NoticeWhat.Shown, NoticeWho.App), new(at.AddDays(-1).AddSeconds(15), NoticeWhat.TimedOut, NoticeWho.App)]
        };
        foreach (var entry in new[] { waiting, longEntry, hebrew })
            history.BeginNow(entry);
        var nav = new HistoryNavigation(dana.Model, _ => { }, _ => Task.CompletedTask);
        var app = HistoryDisplay.Presentation(entry => HistoryDisplay.Buttons(entry, entry.Id == waiting.Id
            ? new(HistorySession.Open, RequestState.Waiting, true) : new(HistorySession.Open), nav));

        var folder = Environment.GetEnvironmentVariable("SCREENS_DIR") ?? Path.Combine(Path.GetTempPath(), "agents-messager-screens");
        Directory.CreateDirectory(folder);
        foreach (var dark in new[] { false, true })
        {
            PDLook.Use(dark);
            var mode = dark ? "dark" : "light";
            await Save("waiting", history, waiting.Id, 2);
            await Save("long", history, longEntry.Id, 2);
            await Save("hebrew-150", history, hebrew.Id, 1.5);
            await Save("empty", new NoticeHistory(null), null, 2);

            async Task Save(string name, NoticeHistory source, Guid? open, double scale)
            {
                var feed = new NoticeFeed(source);
                feed.Reload();
                await PictureWorld.WaitFor("history loaded", () => Task.FromResult(!feed.Loading));
                feed.OpenId = open;
                var page = new NoticeHistoryPage(feed, app, () => dana.Model.Settings.HistoryDays);
                PDPicture.Save(page, Path.Combine(folder, $"history-{name}-{mode}.png"), 510, 680, scale,
                    title: HistoryDisplay.Title, rounded: true);
            }
        }
        // The production Settings and Log views also appear in their existing picture suites.
        WpfHost.Save("history-settings", () => KitPictures.Settings(dana.Model.Settings), 540, 740, explicitLightSuffix: true);
        dana.Model.Tab = MainTab.Log;
        WpfHost.Save("history-log", () => MainPage.Picture(dana.Model), 860, 560, explicitLightSuffix: true);
    });
}
