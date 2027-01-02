using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace AgentsMessager.App;

internal static class HistorySheetGuard
{
    internal static bool AcceptsMouse(TimeSpan elapsed) => elapsed >= TimeSpan.FromMilliseconds(700);

    private sealed class Gate
    {
        internal long Opened;
        internal bool WaitsForWindow, KeyPressed;
    }
    private static readonly ConditionalWeakTable<Window, Gate> gates = new();

    /// <summary>The click or key that was meant for the history must not reach this window. A pop-up never takes the focus.</summary>
    internal static void Attach(Window window, bool focus = true)
    {
        var gate = gates.GetValue(window, Register);
        (gate.Opened, gate.WaitsForWindow, gate.KeyPressed) = (Stopwatch.GetTimestamp(), !window.IsVisible, false);
        if (!focus) return;
        if (window.IsLoaded) Focus(window);
        else window.Loaded += Once;

        void Once(object sender, RoutedEventArgs e)
        {
            window.Loaded -= Once;
            Focus(window);
        }
    }

    private static Gate Register(Window window)
    {
        var gate = new Gate();
        bool Ready() => AcceptsMouse(Stopwatch.GetElapsedTime(gate.Opened));
        window.IsVisibleChanged += (_, _) =>
        {
            if (window.IsVisible && gate.WaitsForWindow) (gate.Opened, gate.WaitsForWindow) = (Stopwatch.GetTimestamp(), false);
        };
        void Guard(object sender, MouseButtonEventArgs e)
        {
            if (!Ready()) e.Handled = true;
        }
        window.PreviewMouseDown += Guard;
        window.PreviewMouseUp += Guard;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space)) return;
            if (!Ready() || e.IsRepeat && !gate.KeyPressed) e.Handled = true;  // still held down from the history
            else gate.KeyPressed = true;
        };
        return gate;
    }

    private static void Focus(Window window)
    {
        window.Focusable = true;
        window.Focus();
        Keyboard.Focus(window);
    }
}
