using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using PadinaDesign;
using static PadinaDesign.PD;

namespace AgentsMessager.App;

internal static class SetupAgainRow
{
    internal static PDRow Build(SettingsModel model)
    {
        const string title = "Your agents need to be set up again";
        const string explanation = "Uninstalling removed the setup of Claude Code and Codex. Your sessions and connections are still here.";
        const string failure = "Some steps failed. Settings has the details.";
        var button = new PDButton("Set up agents", async () => await model.SetUpAgents(), explanation, PDButtonKind.Filled, small: true);
        var text = Text(explanation, PDFont.Body, PDColor.SecondaryInk, wrap: true);
        AutomationProperties.SetLiveSetting(text, AutomationLiveSetting.Polite);
        var progress = PairingSheet.Busy("Setting up your agents");
        var row = new PDRow(new PDSign(PDRole.Fix, PDGlyph.Warning), title, titleLines: 2,
            line: text, actions: [button, progress]);
        PairingSheet.Observe(row, model, () =>
        {
            var message = model.SetupFailed ? failure : explanation;
            if (text.Text != message)
            {
                text.Text = message;
                AutomationProperties.SetHelpText(button, message);
                UIElementAutomationPeer.FromElement(text)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
            }
            button.IsEnabled = !model.SettingUp;
            progress.Visibility = model.SettingUp ? Visibility.Visible : Visibility.Collapsed;
        });
        return row;
    }
}
