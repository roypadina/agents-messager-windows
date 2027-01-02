using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;

namespace AgentsMessager.App;

internal static class HistorySheetGuard
{
    internal static bool AcceptsMouse(TimeSpan elapsed) => elapsed >= TimeSpan.FromMilliseconds(700);

    private sealed class Gate { internal long Opened; }
    private static readonly ConditionalWeakTable<Window, Gate> gates = new();

    internal static void Attach(Window window)
    {
        var gate = gates.GetValue(window, Register);
        gate.Opened = Stopwatch.GetTimestamp();
        if (window.IsLoaded) Focus(window);
    }

    private static Gate Register(Window window)
    {
        var gate = new Gate();
        bool Ready() => AcceptsMouse(Stopwatch.GetElapsedTime(gate.Opened));
        window.IsVisibleChanged += (_, _) =>
        {
            if (window.IsVisible) gate.Opened = Stopwatch.GetTimestamp();
        };
        void Guard(object sender, MouseButtonEventArgs e)
        {
            if (!Ready()) e.Handled = true;
        }
        window.PreviewMouseDown += Guard;
        window.PreviewMouseUp += Guard;
        window.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Enter or Key.Space && (!Ready() || e.IsRepeat)) e.Handled = true;
        };
        window.Loaded += (_, _) => Focus(window);
        return gate;
    }

    private static void Focus(Window window)
    {
        window.Focusable = true;
        window.Focus();
        Keyboard.Focus(window);
    }
}
