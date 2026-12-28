using System.Text.Json;
using System.Windows;

namespace AgentsMessager.App;

internal sealed record MainPlacement(double SidebarWidth, WindowPlacement Window)
{
    public static MainPlacement Default { get; } = new(280, new(Rect.Empty, false));

    public static MainPlacement Load(Home home) => WindowPlacement.Load(home, "main-window.json", json =>
        new MainPlacement(WindowPlacement.Read(json, "sidebarWidth", 280), WindowPlacement.From(json, 860, 560, 760, 480)), Default);

    public void Restore(Window window) => Window.Restore(window);

    public static void Save(Home home, Window window, double sidebarWidth) =>
        WindowPlacement.Save(home, "main-window.json", window, writer => writer.WriteNumber("sidebarWidth", sidebarWidth));
}
