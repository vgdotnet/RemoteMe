using RemoteMe.Core.Model;
using RemoteMe.Core.Sessions;

namespace RemoteMe.Tests.Model;

public sealed class KeyboardLayoutsTests {
    [Theory]
    [InlineData(null, null)]
    [InlineData("00000409", "00000409")]
    [InlineData("00000419", "00000419")]
    [InlineData("0000040a", null)]
    [InlineData("", null)]
    [InlineData("english", null)]
    public void Of_KeepsOnlyTheLayoutsTheFormOffers(string? stored, string? expected) {
        Assert.Equal(expected, KeyboardLayouts.Of(stored));
    }

    [Fact]
    public void Choices_AreEnglishAndRussian() {
        Assert.Equal(["00000409", "00000419"], KeyboardLayouts.Choices.Select(c => c.Id));
    }

    [Fact]
    public void Request_CarriesTheLayoutOfTheConnection() {
        var connection = SampleData.Settings().Connections[0] with { KeyboardLayout = "00000419" };

        Assert.Equal("00000419", RdpConnectRequest.For(connection).KeyboardLayout);
    }

    [Fact]
    public void Request_ForAVm_CarriesTheLayoutToo() {
        var vm = SampleData.Settings().Connections[1] with { KeyboardLayout = "00000409" };

        Assert.Equal("00000409", RdpConnectRequest.For(vm).KeyboardLayout);
    }

    [Fact]
    public void Request_WithoutALayout_TakesThisComputers() {
        Assert.Null(RdpConnectRequest.For(SampleData.Settings().Connections[0]).KeyboardLayout);
    }
}
