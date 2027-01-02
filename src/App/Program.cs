using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Win32;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.App;

internal static class Program
{
    private const string Title = "Agents Messager";
    [STAThread]
    private static int Main(string[] args)
    {
        // The uninstaller waits on the parent. This worker only runs the bounded Claude Code step.
        if (args is [Cleanup.ClaudeWorker]) return Cleanup.RunClaude(Executable());

        var options = StartOptions.Start(args);
        Desktop? desktop = null;
        Home? home = null;
        try
        {
            if (options.Cleanup) return Cleanup.Run(Executable(), Title);
            var dispatcher = Dispatcher.CurrentDispatcher;
            using var instance = SingleInstance.Claim(Title, options.Quit ? StartOptions.QuitFlag : options.Line,
                text => dispatcher.InvokeAsync(() => desktop?.Receive(text)));
            if (instance is null || options.Quit) return 0;

            Identity.Protector = new WindowsSecrets();
            home = Home.Current;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            PDLook.Start(app, Title, PDAccent.Sky, AppIcon.Picture());
            desktop = new Desktop(app, home, Executable(), instance.StopTaking, options.BySetup);
            app.Startup += (_, _) => desktop.Begin(options);
            return app.Run();
        }
        catch (Exception error)
        {
            if (options.Cleanup || options.Quit) return 1;
            StartError(error, home, desktop?.SetupWatches ?? options.BySetup, desktop?.Ready == true);
            return 1;
        }
    }

    private static string Executable() => Environment.ProcessPath ??
        throw new InvalidOperationException("Cannot find the Agents Messager executable.");

    private static void StartError(Exception error, Home? home, bool quietFailure, bool crashed = false)
    {
        if (quietFailure || crashed)
        {
            string? file = null;
            // The type and the place, never the message: it can hold words of a session.
            try
            {
                home ??= Home.Current;
                file = home.File("last-error.txt");
                System.IO.Directory.CreateDirectory(home.Path);
                System.IO.File.WriteAllText(file, $"{DateTimeOffset.Now:O}\n{error.GetType()}\n{error.StackTrace}\n");
            }
            catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException or AMError) { }
            if (!quietFailure)
                MessageBox.Show($"Agents Messager had to close. Start it again from the Start menu. Details for a bug report: {file}",
                    Title, MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var words = error is AgentSocketError.Io && error.Message.Contains("already listens", StringComparison.Ordinal)
            ? "An agents-messager daemon or another copy of Agents Messager holds the connection for this data folder. End it first, then open Agents Messager again."
            : Shown.ErrorText(error);
        MessageBox.Show(words, "Agents Messager cannot start", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    internal static void Copy(string text) => Clipboard.SetDataObject(new DataObject(DataFormats.UnicodeText, text), copy: true);

    private static void CopyHtml(string html, string plain)
    {
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        var body = html.IndexOf("<body", StringComparison.Ordinal);
        var first = body >= 0 ? html.IndexOf('>', body) + 1 : 0;
        var last = html.LastIndexOf("</body>", StringComparison.Ordinal);
        if (last < first) last = html.Length;
        const string header = "Version:1.0\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";
        var start = string.Format(CultureInfo.InvariantCulture, header, 0, 0, 0, 0).Length;
        var before = html[..first] + startMarker;
        var after = endMarker + html[last..];
        var fragment = start + Encoding.UTF8.GetByteCount(before);
        var endFragment = fragment + Encoding.UTF8.GetByteCount(html.AsSpan(first, last - first));
        var end = endFragment + Encoding.UTF8.GetByteCount(after);
        var data = new DataObject();
        data.SetData(DataFormats.Html, string.Format(CultureInfo.InvariantCulture, header, start, end, fragment, endFragment) + before + html[first..last] + after);
        data.SetData(DataFormats.UnicodeText, plain);
        Clipboard.SetDataObject(data, copy: true);
    }

    private sealed class Desktop
    {
        private readonly Application app;
        private readonly Home home;
        private readonly Action stopTaking;
        private readonly string exe;
        private readonly AppStart start;
        private readonly SignInStart signIn;
        private readonly bool bySetup;
        private readonly long startedAt = Stopwatch.GetTimestamp();
        private readonly List<StartOptions> pending = [];
        private KitParts? kit;
        private HistoryDisplay? history;
        private AboutWindow? about;
        private MainWindow? main;
        private StatusTray? tray;
        private PopupQueue? popups;
        private SettingsWindow? settings;
        private PDWindow? name, notice;
        private PDWindow? pairing;
        private PairingModel? shownPairing;
        private Task? starting;
        private Task? stopping;
        internal bool Ready { get; private set; }
        /// <summary>The setup watches a new version for 30 seconds and goes back when it ends with an error: no box may hold the program open.</summary>
        internal bool SetupWatches => bySetup && Stopwatch.GetElapsedTime(startedAt) < TimeSpan.FromSeconds(60);
        private int exitCode;
        private bool activatePairing = true;

        internal Desktop(Application app, Home home, string exe, Action stopTaking, bool bySetup)
        {
            (this.app, this.home, this.exe, this.stopTaking) = (app, home, exe, stopTaking);
            this.bySetup = bySetup;
            signIn = new SignInStart(Title, exe, StartOptions.Background);
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler(WindowLoaded));
            var presence = new SystemUserPresence(
                () => pairing is { IsVisible: true } owner ? new WindowInteropHelper(owner).Handle : 0,
                message => { if (pairing is { IsVisible: true } owner) PDWindow.Tell(owner, Title, message); });
            start = new AppStart(home, presence, Copy, CopyHtml, line => Trace.TraceInformation(line))
            {
                Built = Built,
                ShowWindow = (tab, activate) => ShowMain(tab, activate, requireName: false),
            };
            app.SessionEnding += SessionEnding;
            app.DispatcherUnhandledException += (_, e) =>
            {
                const int clipboardBusy = unchecked((int)0x800401D0);
                if (e.Exception is ExternalException { HResult: clipboardBusy })
                {
                    e.Handled = true;
                    PDWindow.Tell(app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive && w is not PDPanelWindow), Title, "Could not open the clipboard.");
                }
                else if (SetupWatches)
                {
                    e.Handled = true;
                    StartError(e.Exception, home, quietFailure: true);
                    _ = End(1);
                }
            };
        }

        internal async void Begin(StartOptions options)
        {
            if (stopping is not null) return;
            try
            {
                starting = Start(options);
                await starting;
                if (stopping is null && options.Install) await kit!.InstallUpdate();
            }
            catch (Exception error)
            {
                exitCode = 1;
                if (stopping is not null) return;
                StartError(error, home, SetupWatches, Ready);
                await End(1);
            }
        }

        private async Task Start(StartOptions options)
        {
            if (!home.IsTestHome)  // a test copy must not take over the links
            {
                try { LinkHandler.Register(exe); }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or System.IO.IOException)
                {
                    Trace.TraceWarning("invite links are not registered: " + e.GetType().Name);  // pasting a link still works
                }
            }
            var existingInstall = AppStart.RanBefore(home);
            if (options.Link is { } link) start.OpenLink(link);
            await start.Start();
            if (stopping is not null) return;
            if (options.Open) ShowMain(start.Model!.Tab, true);
            else if (!options.Quiet && start.Settings!.NeedsName) ShowName(start.Model!.Tab);
            await kit!.Begin(options.Outcome, existingInstall, options.Quiet);
            if (stopping is not null) return;
            Ready = true;
            SystemEvents.PowerModeChanged += PowerModeChanged;
            SystemEvents.SessionSwitch += SessionSwitch;
            foreach (var request in pending) _ = Handle(request);
            pending.Clear();
        }

        internal void Receive(string message)
        {
            if (stopping is not null || StartOptions.FromLine(message) is not { } options) return;
            if (options.Quit) { _ = End(); return; }
            if (options.Cleanup) return;
            if (Ready) _ = Handle(options);
            else pending.Add(options);
        }

        private async Task Handle(StartOptions options)
        {
            if (stopping is not null) return;
            try
            {
                if (options.Link is { } link) start.OpenLink(link);
                if (options.Outcome is { } outcome) await kit!.Updater.ApplyOutcome(outcome);
                if (stopping is not null) return;
                if (options.Open)
                {
                    ShowMain(start.Model!.Tab, true);
                    kit!.Guide.UserOpenedApp();
                }
                else if (!options.Quiet && options.Outcome is { Failed: false }) kit!.Guide.UserOpenedApp();
                if (options.Install) await kit!.InstallUpdate();
            }
            catch (Exception error) { Trace.TraceWarning("Start request failed: " + error.GetType().Name); }
        }

        private bool ShowsWindow() => app.Windows.OfType<Window>().Any(w => w.IsVisible && w.WindowState != WindowState.Minimized)
            || popups?.IsShowing == true;

        // As on the Mac: the guide may open over the main window, Settings and About, never over something that waits for an answer.
        private bool GuideWaits() => popups?.IsShowing == true || kit?.Cards.Entries().Count > 0 ||
            app.Windows.OfType<Window>().Any(w => w.IsVisible && w.WindowState != WindowState.Minimized && w != main && w != settings && w != about && w != history?.Window);

        private void MakeWay()
        {
            tray?.ClosePanel();
            kit?.MakeWay();
        }

        private void WindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is not PDWindow { IsVisible: true } window) return;
            MakeWay();
            history?.Reload();
            window.Closed -= HistoryWindowChanged;
            window.Closed += HistoryWindowChanged;
        }

        private void HistoryWindowChanged(object? sender, EventArgs e) => history?.Reload();

        private void ShowHistory()
        {
            if (stopping is not null) return;
            MakeWay();
            history?.Bring();
        }

        private bool OtherSheet(NoticeEntry entry) => app.Windows.OfType<PDWindow>().Any(w =>
            w.IsVisible && w != main && w != settings && w != about && w != history?.Window &&
            !(w == pairing && entry.Kind == "pairing" && shownPairing?.Info?.Id == entry.Refs.GetValueOrDefault("pairing")) &&
            !(w.Tag is FileQuestion q && entry.Kind == "files" && HistoryAvailability.Matches(q, entry)));

        private void BringFileReview(string chat)
        {
            if (main is null) return;
            ShowMain(MainTab.Chats, true, requireName: false);
            if (main.OwnedWindows.OfType<PDWindow>().FirstOrDefault(w => w.IsVisible && w.Tag is FileQuestion q && q.Chat == chat) is { } sheet)
            {
                sheet.Bring();
                HistorySheetGuard.Attach(sheet);
            }
            else HistorySheetGuard.Attach(main);
        }

        private void BringPairingReview(PairingInfo info)
        {
            ShowMain(MainTab.Connections, true, requireName: false);
            start.Model!.Review(info, fromHistory: true);
            if (pairing is { } sheet)
            {
                sheet.Bring();
                HistorySheetGuard.Attach(sheet);
            }
            else if (main is not null) HistorySheetGuard.Attach(main);
        }

        private void Built()
        {
            if (stopping is not null) return;
            var model = start.Model!;
            kit = new KitParts(app, model, start.Settings!, signIn, ShowsWindow, GuideWaits,
                () => popups?.IsShowing == true, () => _ = End());
            var actions = new WindowActions(tab => ShowMain(tab, true), Add, ShowSettings, ShowAbout, () => _ = End(),
                kit.App.CanUpdate, kit.CheckForUpdates, () => ShowReport(FeedbackKind.Bug), ShowHistory);
            main = new MainWindow(model, showSettings: actions.Settings, showAbout: actions.About, quit: actions.Quit,
                canUpdate: actions.CanUpdate, checkForUpdate: actions.CheckForUpdate, reportBug: actions.ReportBug, showHistory: actions.History);
            main.IsVisibleChanged += (_, _) =>
            {
                if (!main.IsVisible && pairing is { } sheet && sheet.Owner == main) sheet.Close();
            };
            model.PropertyChanged += ModelChanged;
            popups = new PopupQueue(model, start.Popup!, p =>
            {
                ShowMain(MainTab.Connections, true, requireName: false);
                model.Review(p, fromCard: true);
                if (pairing is { } window) window.Bring();
            }, MakeWay, chat => { model.Select(chat); ShowMain(MainTab.Chats, true); })
            {
                OtherSheet = OtherSheet
            };
            history = new(start.Notices!, model, popups, kit.Updater,
                chat =>
                {
                    model.Select(chat);
                    ShowMain(MainTab.Chats, true);
                    HistorySheetGuard.Attach(main);  // its Decline and Save buttons can be under a double click
                }, BringFileReview, BringPairingReview);
            tray = new StatusTray(model, actions, popups.ReviewApprovals, popups.ReviewFiles, kit);
        }

        private void Add()
        {
            ShowMain(MainTab.Connections, true, requireName: false);
            start.Model!.AddConnection();
            if (pairing is { } window) window.Bring();
        }

        private void ShowMain(MainTab tab, bool activate, bool requireName = true)
        {
            if (stopping is not null) return;
            MakeWay();
            activatePairing = activate;
            if (requireName && start.Settings?.NeedsName == true) { ShowName(tab); return; }
            TellUsage();
            if (main is null) return;
            start.Model!.Tab = tab;
            // WPF refuses to show a maximised window without activating it.
            main.ShowActivated = activate || main.WindowState == WindowState.Maximized;
            if (activate) { main.Bring(); return; }
            main.Show();
            // In front of other programs, while the user goes on typing in theirs.
            (main.Topmost, main.Topmost) = (true, false);
        }

        private void ShowName(MainTab then)
        {
            MakeWay();
            if (name is null)
            {
                name = NamePrompt.Window(Title, start.Settings!, kit!.Usage,
                    () => { name?.Close(); ShowMain(then, true); }, kit.UsageSwitchShown);
                name.Closed += (_, _) =>
                {
                    name = null;
                    if (stopping is null) kit?.Guide.UserOpenedApp();
                };
            }
            name.Bring();
        }

        /// <summary>The first window the user gets brings the usage switch with it, where no window has shown it yet.</summary>
        private void TellUsage() => app.Dispatcher.BeginInvoke(() =>
        {
            if (stopping is not null || notice is not null || name is not null || kit is not { UsageSwitchNotShown: true } parts) return;
            notice = NamePrompt.UsageNotice(Title, parts.Usage, parts.UsageSwitchShown);
            notice.Closed += (_, _) => notice = null;
            notice.Bring();
        }, DispatcherPriority.ApplicationIdle);

        private void ShowSettings()
        {
            if (stopping is not null || start.Settings is not { } model || kit is null) return;
            MakeWay();
            TellUsage();
            if (settings is null)
            {
                settings = new SettingsWindow(model, signIn, kit, ShowAbout, start.Notices, ShowHistory);
                settings.Closed += (_, _) => settings = null;
            }
            if (!settings.IsVisible) kit.Usage.Count(UsageCounter.SettingsOpened);
            settings.Open();
        }

        private void ShowAbout()
        {
            if (stopping is not null || kit is null) return;
            MakeWay();
            if (about is null)
            {
                about = new AboutWindow(kit, message => start.Model!.Error = message);
                about.Closed += (_, _) => about = null;
            }
            about.Bring();
        }

        private void ShowReport(FeedbackKind kind)
        {
            if (stopping is not null || kit is null) return;
            MakeWay();
            kit.Cards.Report.Show(kind);
        }

        private void ModelChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(AppModel.Pairing) || stopping is not null) return;
            var model = start.Model!;
            var current = model.Pairing;
            if (current == shownPairing) return;
            pairing?.Close();
            if (current is null) return;
            MakeWay();
            var owner = main is { IsVisible: true } ? main : null;
            var window = new PDWindow(Title, PairingSheet.Build(current, () => pairing?.Close(), scrolls: true),
                Math.Min(520, SystemParameters.WorkArea.Width - 24))
            {
                Owner = owner, ShowInTaskbar = owner is null, ShowActivated = activatePairing,
                WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
                MaxHeight = SystemParameters.WorkArea.Height - 24,
            };
            (pairing, shownPairing) = (window, current);
            PanelParts.WindowKeys(window, () => ShowSettings(), escape: true);
            if (current.FromHistory) HistorySheetGuard.Attach(window);
            else if (activatePairing) window.Loaded += PanelParts.FocusFirst;
            string? presented = null;
            void PresentPairing()
            {
                if (!window.IsLoaded || !window.IsVisible || current.Info is not { State: not "ended" } info) return;
                if (presented != info.Id)
                {
                    presented = info.Id;
                    if (!current.FromCard) model.PresentPairing(info);
                }
                current.NoticeShowing = true;
            }
            void PairingChanged(object? sender, PropertyChangedEventArgs e) => PresentPairing();
            current.PropertyChanged += PairingChanged;
            window.Loaded += (_, _) => PresentPairing();
            window.IsVisibleChanged += (_, _) =>
            {
                if (!window.IsVisible) current.NoticeShowing = false;
                else PresentPairing();
            };
            window.Closed += (_, _) =>
            {
                current.PropertyChanged -= PairingChanged;
                if (stopping is null && presented is { } id && current is { Step: PairingStep.Pairing, Info.State: not "ended" })
                    model.Notices?.Step(NoticeHistory.Id(id), NoticeWhat.Closed, NoticeWho.You);
                if (pairing == window)
                {
                    (pairing, shownPairing) = (null, null);
                    activatePairing = true;
                }
                if (model.Pairing == current) model.Pairing = null;
            };
            if (activatePairing) window.Bring();
            else window.Show();
        }

        private void PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
                app.Dispatcher.InvokeAsync(() => { if (stopping is null) start.Woke(); });
            else if (e.Mode == PowerModes.Suspend)
                app.Dispatcher.InvokeAsync(() => kit?.MakeWay());
        }

        private void SessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock)
                app.Dispatcher.InvokeAsync(() => kit?.MakeWay());
        }

        private void SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            // WPF shuts down as soon as this event returns. Give the engine time to flush while the dispatcher is alive.
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            timer.Tick += (_, _) => frame.Continue = false;
            var finish = Stop();
            if (!finish.IsCompleted)
            {
                _ = finish.ContinueWith(_ => app.Dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
                timer.Start();
                Dispatcher.PushFrame(frame);
                timer.Stop();
            }
        }

        private Task Stop() => stopping ??= Finish();

        private async Task Finish()
        {
            // A quit can arrive while Runtime.Start is still opening the socket.
            try
            {
                stopTaking();
                try { if (starting is { } startTask) await startTask.WaitAsync(TimeSpan.FromSeconds(10)); }
                catch (Exception) { exitCode = 1; }
                SystemEvents.PowerModeChanged -= PowerModeChanged;
                SystemEvents.SessionSwitch -= SessionSwitch;
                history?.Dispose();
                history = null;
                start.Model?.StopNotices();
                kit?.Dispose();
                kit = null;
                popups?.Dispose();
                tray?.Dispose();
                if (start.Model is { } model) model.PropertyChanged -= ModelChanged;
                settings?.CloseForShutdown();
                main?.CloseForShutdown();
            }
            finally
            {
                try
                {
                    var stop = start.Stop();
                    // A timed-out start can still be holding the engine that Stop needs.
                    if (starting is not { IsCompleted: false }) await stop;
                }
                catch (Exception error) { Trace.TraceError("Agents Messager stop failed: " + error.GetType().Name); }
            }
        }

        private async Task End(int exitCode = 0)
        {
            if (exitCode != 0) this.exitCode = exitCode;
            try { await Stop(); }
            catch (Exception error)
            {
                this.exitCode = 1;
                Trace.TraceError("Agents Messager shutdown failed: " + error.GetType().Name);
            }
            finally
            {
                if (!app.Dispatcher.HasShutdownStarted) app.Shutdown(this.exitCode);
            }
        }
    }
}
