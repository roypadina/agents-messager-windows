using System.Windows;
using PadinaDesign;
using PadinaKit;
using static PadinaDesign.PD;

namespace AgentsMessager.App;

internal static class NamePrompt
{
    internal static PDWindow Window(string title, SettingsModel model, UsageData usage, Action done, Action closed)
    {
        var view = Build(model, done, scrolls: true, usage: usage);
        var room = SystemParameters.WorkArea;
        var window = new PDWindow(title, view, Math.Min(440, room.Width - 24)) { MaxHeight = room.Height - 24 };
        window.Loaded += PanelParts.FocusFirst;
        PanelParts.WindowKeys(window, escape: true);
        window.Closed += (_, _) => closed();
        return window;
    }

    /// <summary>For a copy whose first window never showed the switch.</summary>
    internal static PDWindow UsageNotice(string title, UsageData usage, Action closed)
    {
        PDWindow window = null!;
        var done = new PDButton("Done", () => window.Close(), "Close this window (Enter)", PDButtonKind.Filled) { IsDefault = true };
        window = new PDWindow(title, new PDSetupSheet("Usage data", "", UsageSettings.WelcomeGroup(usage, "Settings › Usage Data"), [done]), 440);
        PanelParts.WindowKeys(window, escape: true);
        window.Closed += (_, _) => closed();
        return window;
    }

    internal static FrameworkElement Build(SettingsModel model, Action done, bool showRunning = false, string? setupSummary = null,
        bool scrolls = false, UsageData? usage = null)
    {
        var saving = false;
        var name = PanelParts.Entry("Your name", model.Name, value => model.Name = value, "Your name");
        PDButton? go = null;
        async void Save()
        {
            if (saving || string.IsNullOrWhiteSpace(model.Name)) return;
            saving = true;
            go!.IsEnabled = false;
            try { if (await model.SaveName()) done(); }
            finally { saving = false; go.IsEnabled = !string.IsNullOrWhiteSpace(model.Name); }
        }
        go = new PDButton("Continue", Save, "Save the name (Enter)", PDButtonKind.Filled).Default();
        PairingSheet.Observe(name, model, () =>
        {
            go.IsEnabled = !saving && !string.IsNullOrWhiteSpace(model.Name);
            if (!name.IsKeyboardFocusWithin && name.Text != model.Name) name.Text = model.Name;
        });
        var feedback = new Live<(string? Message, bool Running, string? Setup)>(model,
            () => (model.Message, showRunning || model.SettingUp, setupSummary ?? model.FirstRunSetup),
            state => V(6, state.Message is { } error ? PanelParts.Hint(error, problem: true) : null,
                state.Running ? H(7, PairingSheet.Busy("Setting up your agents"), PanelParts.Hint("Setting up your agents…")) : null,
                state.Setup is { } summary ? Box(PanelParts.Selectable("Agent setup summary", summary.Replace("`", ""), PDFont.Meta),
                    PDColor.Soft, PDRadius.Quote, 10, 10) : null));
        return Content(name, go, model.NeedsName, scrolls, feedback, usage);
    }

    internal static FrameworkElement Content(FrameworkElement name, PDButton go, bool firstStart, bool scrolls,
        UIElement? feedback = null, UsageData? usage = null) =>
        PanelParts.ReadingOrder(new PDSetupSheet("What should other people call you?", "",
            V(8, Text("This is the name your connections see for you, on your invitations and in their list. You can change it later in Settings, and they get the new name.",
                PDFont.Body, PDColor.SecondaryInk, wrap: true), name,
                firstStart ? PanelParts.Hint("Agents Messager lives in the tray, beside the clock. Windows can hide its icon behind the ^ arrow there: drag it out, or open the app again from the Start menu to get its window.") : null,
                usage is null ? null : UsageSettings.WelcomeGroup(usage, "Settings › Usage Data"),
                feedback), [go], scrolls: scrolls) { VerticalAlignment = VerticalAlignment.Top });
}
