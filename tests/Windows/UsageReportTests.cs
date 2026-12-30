using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AgentsMessager.App;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class UsageReportTests
{
    [Fact]
    public Task UsageWaitsForTheNameWindowAndKeepsTheChoice() => WpfHost.Run(async () =>
    {
        await using var world = new PanelWorld();
        var fresh = await world.PersonNamed("");
        using var relay = new TcpListener(IPAddress.Loopback, 0);
        relay.Start();
        var built = KitParts.Describe(fresh.Home) with
        {
            FeedbackEndpoint = new Uri($"http://127.0.0.1:{((IPEndPoint)relay.LocalEndpoint).Port}/"),
            UpdateFeed = null,
        };
        var settings = new SettingsModel(fresh.Engine, fresh.Home);
        var signIn = new SignInStart("Agents Messager", "fixture.exe", "--background");
        using var kit = new KitParts(Application.Current, fresh.Model, settings, signIn,
            () => false, () => false, () => false, () => { }, fixtureApp: built);
        var now = DateTimeOffset.UtcNow;
        kit.Usage.Start(now.AddDays(-1));
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(3));
        Assert.False(await kit.Usage.SendIfDueAsync(now, now.AddDays(-1), limit.Token));
        Assert.False(relay.Pending());

        var window = NamePrompt.Window("Agents Messager", settings, kit.Usage, () => { }, kit.UsageSwitchShown);
        window.ShowActivated = false;
        window.Show();
        try
        {
            Assert.True(kit.Usage.AwaitingWelcome);
            var toggle = Assert.Single(Elements(window).OfType<CheckBox>());
            Assert.True(toggle.IsChecked);
            toggle.IsChecked = false;
            Assert.False(kit.Usage.Enabled);
            Assert.True(kit.Usage.AwaitingWelcome);
        }
        finally { window.Close(); }

        Assert.False(kit.Usage.AwaitingWelcome);
        var reopened = new UsageData(built, KitStore.For(built), KitParts.Build, () => new(null, false, false));
        Assert.False(reopened.Enabled);
    });

    /// <summary>A name set by command, or a copy of 0.6.1: the name is there, but no window has shown the switch.</summary>
    [Fact]
    public Task ACopyWithANameWaitsUntilTheNoticeShowedTheSwitch() => WpfHost.Run(async () =>
    {
        await using var world = new PanelWorld();
        var named = await world.PersonNamed("Dana");
        var built = KitParts.Describe(named.Home) with { FeedbackEndpoint = new Uri("http://127.0.0.1:9/"), UpdateFeed = null };
        var signIn = new SignInStart("Agents Messager", "fixture.exe", "--background");
        KitParts Parts() => new(Application.Current, named.Model, new SettingsModel(named.Engine, named.Home), signIn,
            () => false, () => false, () => false, () => { }, fixtureApp: built);
        using (var kit = Parts())
        {
            Assert.True(kit.UsageSwitchNotShown);
            var notice = NamePrompt.UsageNotice("Agents Messager", kit.Usage, kit.UsageSwitchShown);
            notice.ShowActivated = false;
            notice.Show();
            try
            {
                Assert.True(kit.Usage.AwaitingWelcome);
                Assert.True(Assert.Single(Elements(notice).OfType<CheckBox>()).IsChecked);
            }
            finally { notice.Close(); }
            Assert.False(kit.Usage.AwaitingWelcome);
        }
        using var later = Parts();
        Assert.False(later.Usage.AwaitingWelcome);
        Assert.False(later.UsageSwitchNotShown);
    });

    private static IEnumerable<DependencyObject> Elements(DependencyObject root) =>
        LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>().SelectMany(Elements).Prepend(root);

    [Fact]
    public async Task DailyReportMatchesTheWindowsRelayContract()
    {
        using var dirs = new TestDirs();
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        var reply = Receive(listener, limit.Token);
        var now = DateTimeOffset.UtcNow;
        var app = KitParts.Describe(new Home(dirs.New("am-usage"))) with
        {
            Version = "0.6.1",
            UpdateFeed = new Uri("https://example.invalid/appcast.xml"),
            UpdateKey = "unused",
            FeedbackEndpoint = new Uri($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}"),
        };
        var settings = new AppSettings
        {
            ExcludedFolders = ["Example/private-project"],
            PopupSeconds = 22,
            TakeFiles = false,
            FilesFolder = "Example/private-downloads",
        };
        var usage = new UsageData(app, new KitStore(null), KitParts.Build, () => new(true, false, false),
            new Dictionary<string, string>
            {
                [KitParts.Slug] = KitApps.UninstallKeys[KitParts.Slug],
                ["ntfybar-windows"] = $"{Guid.NewGuid():B}_is1",
            }, newId: () => Guid.Parse("abcdef00-1234-4567-89ab-1234abcdef00"),
            appSettings: () => UsageFacts.Settings(new Counts(2, 9, 0, 0, 0), settings, true, false, true));
        usage.Start(now.AddDays(-1));
        usage.Count("messages", 3);
        usage.Count(UsageCounter.SettingsOpened);

        Assert.True(await usage.SendIfDueAsync(now, now.AddDays(-1), limit.Token));
        var (requestLine, headers, body) = await reply;
        Assert.Equal("POST /v1/events HTTP/1.1", requestLine);
        Assert.Equal(KitParts.Slug, headers["User-Agent"]);
        Assert.Equal("en", headers["Accept-Language"]);
        Assert.StartsWith("application/json", headers["Content-Type"]);
        Assert.False(headers.ContainsKey("Cookie"));
        Assert.InRange(body.Length, 1, 8_000);
        Assert.Equal(body, usage.LastReport);
        Assert.DoesNotContain("private-", body);
        Assert.False(await usage.SendIfDueAsync(now, now.AddDays(-1), limit.Token));
        usage.Stop();

        using var json = JsonDocument.Parse(body);
        var report = json.RootElement;
        Assert.Equal(["app", "arch", "build", "counts", "day", "install", "installAge", "lang", "os", "otherApps", "settings", "version"],
            report.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("agentsmessager-windows", report.GetProperty("app").GetString());
        Assert.Equal(now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), report.GetProperty("day").GetString());
        Assert.Equal("ABCDEF00-1234-4567-89AB-1234ABCDEF00", report.GetProperty("install").GetString());
        Assert.Equal("0.6.1", report.GetProperty("version").GetString());
        Assert.Equal("1", report.GetProperty("build").GetString());
        Assert.Equal("1", report.GetProperty("installAge").GetString());
        Assert.Matches(@"\A(10|11)\z", report.GetProperty("os").GetString()!);
        Assert.Matches(@"\A(arm64|x86_64)\z", report.GetProperty("arch").GetString()!);
        Assert.Matches(@"\A([a-z]{2,3}|\?)\z", report.GetProperty("lang").GetString()!);
        Assert.Empty(report.GetProperty("otherApps").EnumerateArray());
        var expected = new Dictionary<string, string>
        {
            ["installSource"] = "direct", ["updateChecks"] = "true", ["autoInstall"] = "false", ["skippedVersion"] = "false",
            ["connections"] = "1-2", ["sessions"] = "6-10", ["excludedFolders"] = "1-2", ["popupSeconds"] = "custom",
            ["agentApprovals"] = "true", ["sendFiles"] = "true", ["takeFiles"] = "false", ["filesFolder"] = "custom",
            ["launchAtLogin"] = "false", ["autoUpdateChecks"] = "true",
        };
        Assert.Equal(expected, report.GetProperty("settings").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!));
        Assert.Equal(new Dictionary<string, int> { ["launches"] = 1, ["messages"] = 3, ["settingsOpened"] = 1 },
            report.GetProperty("counts").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetInt32()));
    }

    private static async Task<(string Request, Dictionary<string, string> Headers, string Body)> Receive(TcpListener listener, CancellationToken token)
    {
        using var client = await listener.AcceptTcpClientAsync(token);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, leaveOpen: true);
        var request = await reader.ReadLineAsync(token) ?? throw new EndOfStreamException();
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadLineAsync(token) is { Length: > 0 } header)
        {
            var colon = header.IndexOf(':');
            headers.Add(header[..colon], header[(colon + 1)..].Trim());
        }
        var buffer = new char[int.Parse(headers["Content-Length"], CultureInfo.InvariantCulture)];
        await reader.ReadBlockAsync(buffer, token);
        await stream.WriteAsync("HTTP/1.1 204 No Content\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), token);
        return (request, headers, new string(buffer));
    }
}
