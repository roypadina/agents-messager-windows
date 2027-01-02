using System.IO;
using System.Windows;
using AgentsMessager.App;
using Microsoft.Win32;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.Tests;

/// <summary>No window is larger than the free part of its screen, and nothing in it is cut off there.</summary>
public sealed class WindowRoomTests
{
    // Work areas without the taskbar: 1920x1080 at 100, 125, 150 and 200 %, and a small laptop at 100 and 125 %.
    private static readonly (string Name, Rect Room)[] Screens =
    [
        ("100", new(0, 0, 1920, 1032)), ("125", new(0, 0, 1536, 816)), ("150", new(0, 0, 1280, 672)), ("200", new(0, 0, 960, 492)),
        ("laptop", new(0, 0, 1366, 720)), ("laptop-125", new(0, 0, 1092.8, 566.4)),
    ];

    [Fact]
    public Task EveryWindowWithAHeight() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var dana = await world.Make("Dana Levi");
        var home = dana.Peer.Home;
        // The place from a larger screen, and the notice that takes room above every tab.
        Files.WriteAtomic("""{"left":300,"top":60,"width":1200,"height":780,"sidebarWidth":310,"maximized":false}"""u8, home.File("main-window.json"));
        Files.WriteAtomic("""{"left":300,"top":60,"width":900,"height":780,"maximized":false}"""u8, home.File(SettingsWindow.PlacementFile));
        Files.WriteAtomic("""{"version":"1.0"}"""u8, home.File("setup-state.json"));
        AutoSetup.NoteUninstall(home);
        var model = world.ModelFor(dana.Peer);
        foreach (var tab in Enum.GetValues<MainTab>())
            OnEveryScreen("main-" + tab.ToString().ToLowerInvariant(), () =>
            {
                model.Tab = tab;
                return new MainWindow(model);
            }, window => ((MainWindow)window).CloseForShutdown());
        OnEveryScreen("history", () => new NoticeHistoryWindow(new NoticeHistoryPage(new NoticeFeed(new NoticeHistory(null)))));
        OnEveryScreen("files", () => new PDWindow("Files to send", FileLookWindow.Build([]), 640, 560));

        var name = $@"Software\am-test-{Guid.NewGuid():N}";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(name);
            var start = new SignInStart("Agents Messager", @"C:\Apps\Example.exe", StartOptions.Background, root);
            using var kit = new KitParts(Application.Current, model, model.Settings, start, () => false, () => false, () => false, () => { });
            OnEveryScreen("settings", () => new SettingsWindow(model.Settings, start, kit, () => { }), window => ((SettingsWindow)window).CloseForShutdown());
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(name, throwOnMissingSubKey: false); }
    });

    /// <summary>Opens it on every screen. At 150 % it is drawn too, as large as it came out there.</summary>
    private static void OnEveryScreen(string name, Func<Window> make, Action<Window>? close = null)
    {
        foreach (var (screen, room) in Screens)
        {
            PDScreen.MadeUp = room;
            try
            {
                var window = make();
                window.ShowActivated = false;
                window.Show();
                var problems = PDScreen.Unreachable(window);
                var (width, height, title) = (window.Width, window.Height, window.Title);
                (close ?? (w => w.Close()))(window);
                Assert.True(problems.Count == 0, $"{name} at {screen}: {string.Join("; ", problems)}");
                if (screen != "150" || window.Content is not FrameworkElement page) continue;
                window.Content = null;
                var folder = Environment.GetEnvironmentVariable("SCREENS_DIR") ?? Path.Combine(Path.GetTempPath(), "agents-messager-screens");
                Directory.CreateDirectory(folder);
                PDPicture.Save(page, Path.Combine(folder, $"room-150-{name}.png"), width, height, 1.5, title, rounded: true);
            }
            finally { PDScreen.MadeUp = null; }
        }
    }
}
