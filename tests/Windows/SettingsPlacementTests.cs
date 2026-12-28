using System.Windows;
using AgentsMessager.App;
using Microsoft.Win32;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class SettingsPlacementTests
{
    [Fact]
    public Task SettingsRestoresItsPositionAndHeightAndKeepsTheMainFile() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var dana = await world.Make("Dana");
        var home = dana.Peer.Home;
        var model = new SettingsModel(dana.Engine, home);
        Files.WriteAtomic("""{"left":40,"top":60,"width":860,"height":560,"sidebarWidth":310,"maximized":true}"""u8, home.File("main-window.json"));
        var name = $@"Software\am-test-{Guid.NewGuid():N}";
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(name);
            var start = new SignInStart("Agents Messager", @"C:\Apps\Example.exe", StartOptions.Background, root);
            var room = PDScreen.Room();
            var left = room.Left + 27;
            var top = room.Top + 48;
            var height = Math.Min(575, room.Height);
            using (var kit = new KitParts(Application.Current, dana.Model, model, start, () => false, () => false, () => false, () => { }))
            {
                var window = new SettingsWindow(model, start, kit, () => { }) { ShowActivated = false };
                window.Show();
                (window.Left, window.Top, window.Height) = (left, top, height);
                window.Close(); // The app keeps Settings hidden for the next use.
                window.CloseForShutdown();
            }
            using (var kit = new KitParts(Application.Current, dana.Model, model, start, () => false, () => false, () => false, () => { }))
            {
                var restored = new SettingsWindow(model, start, kit, () => { }) { ShowActivated = false };
                try
                {
                    restored.Show();
                    Assert.InRange(restored.Left, left - 1, left + 1);
                    Assert.InRange(restored.Top, top - 1, top + 1);
                    Assert.InRange(restored.Height, height - 1, height + 1);
                }
                finally { restored.CloseForShutdown(); }
            }
            var main = MainPlacement.Load(home);
            Assert.Equal(310, main.SidebarWidth);
            Assert.Equal(new Rect(40, 60, 860, 560), main.Window.Bounds);
            Assert.True(main.Window.Maximized);
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(name, throwOnMissingSubKey: false); }
    });
}
