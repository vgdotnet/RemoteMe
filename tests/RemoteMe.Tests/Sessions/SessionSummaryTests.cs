using System.Drawing;
using RemoteMe.Core.Sessions;

namespace RemoteMe.Tests.Sessions;

public sealed class SessionSummaryTests {
    private static readonly Size Desktop = new(2380, 1404);

    [Fact]
    public void Of_AConnectedSession_IsItsResolutionAndScale() {
        Assert.Equal("2380 × 1404 · 125%", SessionSummary.Of(SessionState.Connected, Desktop, 125));
    }

    [Fact]
    public void Of_AConsoleWithoutAScale_IsOnlyItsResolution() {
        Assert.Equal("2380 × 1404", SessionSummary.Of(SessionState.Connected, Desktop, null));
    }

    [Fact]
    public void Of_AConnectedSessionOfUnknownSize_SaysConnected() {
        Assert.Equal("Connected", SessionSummary.Of(SessionState.Connected, null, 125));
    }

    [Theory]
    [InlineData(null, "Not connected")]
    [InlineData(SessionState.Disconnected, "Not connected")]
    [InlineData(SessionState.Failed, "Not connected")]
    [InlineData(SessionState.Connecting, "Connecting...")]
    [InlineData(SessionState.Reconnecting, "Reconnecting...")]
    public void Of_ASessionWithoutADesktop_SaysWhatItIsDoing(SessionState? state, string expected) {
        Assert.Equal(expected, SessionSummary.Of(state, Desktop, 125));
    }
}
