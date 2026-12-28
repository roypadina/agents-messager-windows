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
        Assert.All(tour, page =>
        {
            Assert.False(string.IsNullOrWhiteSpace(page.Title));
            Assert.False(string.IsNullOrWhiteSpace(page.Text));
            Assert.Equal("0.6", page.Introduced);
            Assert.Null(page.Updated);
            Assert.Null(page.Changed);
            foreach (var words in new[] { page.Title, page.Text, page.Picture })
                Assert.DoesNotMatch(new Regex(@"\b(?:Mac|menu[- ]bar|Touch ID|Dock|Finder)\b|⌘",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant), words);
        });
        Assert.Empty(GuidePages.News);
    }

    [Theory]
    [InlineData(false, GuideOpening.Tour)]
    [InlineData(true, GuideOpening.Nothing)]
    public void FirstVersionOffersOnlyTheTour(bool existingInstall, GuideOpening expected)
    {
        const string version = "0.6.0";
        var store = new GuideStore(new KitStore(null));
        var plan = GuideSchedule.Plan(store, GuidePages.News, version, existingInstall, quietLaunch: false);
        Assert.Equal(expected, plan.Opening);
        Assert.Empty(GuideSchedule.PendingNews(store, GuidePages.News, version));
        Assert.All(GuidePages.Tour, page => Assert.Null(GuideSchedule.TourCapsule(page, store.TourSeenVersion)));
        GuideSchedule.ClosedTour(store, version);
        Assert.All(GuidePages.Tour, page => Assert.Null(GuideSchedule.TourCapsule(page, store.TourSeenVersion)));
    }

    [Fact]
    public Task PicturesAreFreshAndInert() => WpfHost.Run(() =>
    {
        foreach (var page in GuidePages.Tour)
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
