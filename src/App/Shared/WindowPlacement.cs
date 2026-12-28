using System.IO;
using System.Text.Json;
using System.Windows;
using PadinaDesign;

namespace AgentsMessager.App;

internal sealed record WindowPlacement(Rect Bounds, bool Maximized)
{
    internal static T Load<T>(Home home, string file, Func<JsonElement, T> read, T fallback)
    {
        try
        {
            if (Files.ReadIfExists(home.File(file)) is not { } bytes) return fallback;
            using var json = JsonDocument.Parse(bytes);
            return read(json.RootElement);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or AMError)
        {
            return fallback;
        }
    }

    internal static WindowPlacement From(JsonElement json, double defaultWidth, double defaultHeight, double minWidth, double minHeight)
    {
        var width = Read(json, "width", defaultWidth);
        var height = Read(json, "height", defaultHeight);
        var bounds = width >= minWidth && height >= minHeight
            ? new Rect(Read(json, "left", 0), Read(json, "top", 0), width, height) : Rect.Empty;
        return new(bounds, json.TryGetProperty("maximized", out var state) && state.ValueKind == JsonValueKind.True);
    }

    internal static double Read(JsonElement json, string key, double fallback) =>
        json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) &&
        double.IsFinite(number) ? number : fallback;

    internal void Restore(Window window)
    {
        if (Bounds.IsEmpty) return;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        (window.Left, window.Top, window.Width, window.Height) = (Bounds.Left, Bounds.Top, Bounds.Width, Bounds.Height);
        window.SourceInitialized += (_, _) =>
        {
            // Check the work area of the nearest screen, including when the saved screen was disconnected.
            var room = PDScreen.Room(window);
            var caption = new Rect(window.Left, window.Top, Math.Min(200, window.Width), 36);
            if (!room.IntersectsWith(caption))
            {
                var primary = PDScreen.Room();
                window.Left = primary.Left + Math.Max(0, (primary.Width - window.Width) / 2);
                window.Top = primary.Top + Math.Max(0, (primary.Height - window.Height) / 2);
            }
            if (Maximized) window.WindowState = WindowState.Maximized;
        };
    }

    internal static void Save(Home home, string file, Window window, Action<Utf8JsonWriter>? extra = null)
    {
        var bounds = window.RestoreBounds;
        if (bounds.IsEmpty || window.WindowState == WindowState.Minimized) return;
        try
        {
            using var buffer = new MemoryStream();
            using (var writer = new Utf8JsonWriter(buffer))
            {
                writer.WriteStartObject();
                extra?.Invoke(writer);
                writer.WriteNumber("left", bounds.Left);
                writer.WriteNumber("top", bounds.Top);
                writer.WriteNumber("width", bounds.Width);
                writer.WriteNumber("height", bounds.Height);
                writer.WriteBoolean("maximized", window.WindowState == WindowState.Maximized);
                writer.WriteEndObject();
            }
            Files.WriteAtomic(buffer.ToArray(), home.File(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or AMError) { }
    }
}
