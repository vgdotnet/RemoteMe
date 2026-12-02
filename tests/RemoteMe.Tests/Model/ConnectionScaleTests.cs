using RemoteMe.Core.Model;
using RemoteMe.Core.Sessions;

namespace RemoteMe.Tests.Model;

public sealed class ConnectionScaleTests {
    [Theory]
    [InlineData(null, null)]
    [InlineData(100, 100)]
    [InlineData(175, 175)]
    [InlineData(200, 200)]
    [InlineData(90, null)]
    [InlineData(130, null)]
    [InlineData(250, null)]
    public void Of_KeepsOnlyTheScalesTheMenuOffers(int? stored, int? expected) {
        Assert.Equal(expected, ConnectionScale.Of(stored));
    }

    [Fact]
    public void Request_CarriesTheScaleOfTheConnection() {
        var connection = SampleData.Settings().Connections[0] with { Scale = 125 };

        Assert.Equal(125, RdpConnectRequest.For(connection).Scale);
    }

    [Fact]
    public void Request_WithoutAScale_FollowsTheMonitor() {
        Assert.Null(RdpConnectRequest.For(SampleData.Settings().Connections[0]).Scale);
    }
}
