using AgentsMessager.App;
using PadinaKit;

namespace AgentsMessager.Tests;

public sealed class StartOptionsTests
{
    [Fact]
    public void StartsAndTheirHandoffsAgree()
    {
        const string link = "agents-messager://pair#example";
        RoundTrip([], new());
        RoundTrip(["--background"], new(Quiet: true));
        RoundTrip([link], new(Link: link));
        RoundTrip(["--quit"], new(Quit: true));
        RoundTrip(["--cleanup"], new(Cleanup: true));
        RoundTrip(["--install-update"], new(Install: true));
        RoundTrip(["--updated-from", "0.5.9"], new(Outcome: new UpdateOutcome("0.5.9", false)));
        RoundTrip(["--update-failed", "1.2.3.4"], new(Outcome: new UpdateOutcome("1.2.3.4", true)));

        static void RoundTrip(string[] args, StartOptions expected)
        {
            Assert.Equal(expected, StartOptions.Parse(args));
            Assert.Equal(expected, StartOptions.FromLine(expected.Line));
            if (expected.Link is not null || expected.Quiet) return;
            expected = expected with { Quiet = true };
            Assert.Equal(expected, StartOptions.Parse(["--background", .. args]));
            Assert.Equal(expected, StartOptions.Parse([.. args, "--background"]));
            Assert.Equal(expected, StartOptions.FromLine(expected.Line));
            Assert.DoesNotContain('\n', expected.Line);
        }
    }

    [Theory]
    [InlineData("--updated-from")]
    [InlineData("--updated-from 0.5.9 extra")]
    [InlineData("--update-failed 0.6.0-beta")]
    [InlineData("--update-failed 999999999999")]
    [InlineData("--update-failed 1.2.3.4.5")]
    [InlineData("--install-update --quit")]
    [InlineData("--background --background")]
    [InlineData("--cleanup-claude")]
    [InlineData("--quit\r")]
    [InlineData("--update-failed  0.6.0")]
    [InlineData(" --quit")]
    [InlineData("agents-messager://pair#example\n--quit")]
    public void RejectsUnexpectedHandoffs(string line) => Assert.Null(StartOptions.FromLine(line));

    [Fact]
    public void AStartAlwaysOpensTheApp()
    {
        // The setup's words over a copy whose version cannot be read.
        Assert.Equal(new(Quiet: true, BySetup: true), StartOptions.Start(["--updated-from", "none", "--background"]));
        Assert.Equal(new(BySetup: true), StartOptions.Start(["--updated-from", "none"]));
        Assert.Equal(new(Outcome: new UpdateOutcome("0.5.9", false), BySetup: true), StartOptions.Start(["--updated-from", "0.5.9"]));
        Assert.True(StartOptions.Start(["agents-messager://pair#exa", "mple"]).Open);
        Assert.False(StartOptions.Start(["--background"]).BySetup);
    }

    [Fact]
    public void ALinkOrVersionCannotSmuggleAnOrder()
    {
        Assert.Null(StartOptions.Parse(["agents-messager://pair#example", "--quit"]));
        Assert.Null(StartOptions.Parse(["--updated-from", "0.5.9 --background"]));
        Assert.Null(StartOptions.Parse(["--updated-from", "0.5.9", "--update-failed", "0.6.0"]));
    }
}
