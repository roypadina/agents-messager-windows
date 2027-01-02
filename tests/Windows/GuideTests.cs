using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using AgentsMessager.App;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class GuideTests
{
    [Fact]
    public void TourPagesFollowTheKitRules()
    {
        var tour = GuidePages.Tour;
        Assert.Equal(["menu-bar", "pair", "agents", "sessions", "safe"], tour.Select(page => page.Id));
        Assert.Empty(GuideRules.Check(tour, GuidePages.News));
        Assert.All(tour.Concat(GuidePages.News), page =>
        {
            Assert.False(string.IsNullOrWhiteSpace(page.Title));
            Assert.False(string.IsNullOrWhiteSpace(page.Text));
            foreach (var words in new[] { page.Title, page.Text, page.Picture })
                Assert.DoesNotMatch(new Regex(@"\b(?:Mac|menu[- ]bar|Touch ID|Dock|Finder)\b|⌘",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), words);
        });
        Assert.All(tour, page => Assert.Equal("0.6", page.Introduced));
        var updatedTourPage = Assert.Single(tour, page => page.Updated is not null);
        Assert.Equal("sessions", updatedTourPage.Id);
        Assert.Equal("0.8.0", updatedTourPage.Updated);
        Assert.Equal(["update-notices", "notification-history"], GuidePages.News.Select(page => page.Id));
        var news = GuidePages.News[0];
        Assert.Equal("0.8.0", news.Introduced);
        Assert.Equal(updatedTourPage.Id, news.ShowInGuide);
        Assert.Contains("## [Unreleased]", KitParts.ReadChangelog());
        Assert.Contains("tray menu and Settings always show it", KitParts.ReadChangelog());
    }

    [Theory]
    [InlineData(false, GuideOpening.Tour)]
    [InlineData(true, GuideOpening.Nothing)]
    public void FirstVersionOffersOnlyTheTour(bool existingInstall, GuideOpening expected)
    {
        const string version = "0.6.0";
        var tour = GuidePages.Tour.Select(page => page with { Updated = null, Changed = null }).ToArray(); // as that version had it
        var store = new GuideStore(new KitStore(null));
        var plan = GuideSchedule.Plan(store, GuidePages.News, version, existingInstall, quietLaunch: false);
        Assert.Equal(expected, plan.Opening);
        Assert.Empty(GuideSchedule.PendingNews(store, GuidePages.News, version));
        Assert.All(tour, page => Assert.Null(GuideSchedule.TourCapsule(page, store.TourSeenVersion)));
        GuideSchedule.ClosedTour(store, version);
        Assert.All(tour, page => Assert.Null(GuideSchedule.TourCapsule(page, store.TourSeenVersion)));
    }

    [Fact]
    public Task PicturesAreFreshAndInert() => WpfHost.Run(() =>
    {
        foreach (var page in GuidePages.Tour.Concat(GuidePages.News))
        {
            var art = page.Art();
            Assert.NotSame(art, page.Art());
            Assert.False(art.IsHitTestVisible);
            Assert.False(art.Focusable);
            Assert.Equal(KeyboardNavigationMode.None, KeyboardNavigation.GetTabNavigation(art));
            var size = new Size(512, 250);
            art.Measure(size);
            Assert.Equal(size, art.DesiredSize);
        }
    });
}
