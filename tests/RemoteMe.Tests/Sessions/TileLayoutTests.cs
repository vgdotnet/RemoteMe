using System.Drawing;
using RemoteMe.Core.Sessions;

namespace RemoteMe.Tests.Sessions;

public sealed class TileLayoutTests {
    [Fact]
    public void SplitAt_WithoutAPlace_IsTheMiddle() {
        Assert.Equal(500, TileLayout.SplitAt(1000, null, 200));
    }

    [Fact]
    public void SplitAt_FollowsTheFraction() {
        Assert.Equal(300, TileLayout.SplitAt(1000, 0.3, 200));
    }

    [Theory]
    [InlineData(0.05, 200)]
    [InlineData(0.95, 800)]
    public void SplitAt_LeavesEachSideTheMinimum(double fraction, int expected) {
        Assert.Equal(expected, TileLayout.SplitAt(1000, fraction, 200));
    }

    [Fact]
    public void SplitAt_ALengthTooShortForTwoMinimums_IsSplitInHalf() {
        Assert.Equal(150, TileLayout.SplitAt(300, 0.2, 200));
    }

    [Theory]
    [InlineData(333, 1000, 0.333)]
    [InlineData(1, 3, 0.333)]
    [InlineData(-5, 1000, 0.0)]
    [InlineData(1200, 1000, 1.0)]
    [InlineData(10, 0, 0.5)]
    public void FractionOf_IsRoundedToThreeDecimals(int position, int length, double expected) {
        Assert.Equal(expected, TileLayout.FractionOf(position, length));
    }

    [Fact]
    public void Tiles_TwoTiles_MeetAtTheLineBetweenTheColumns() {
        var tiles = TileLayout.Tiles(2, new Size(1000, 600), 300, 999);

        Assert.Equal([new Rectangle(0, 0, 300, 600), new Rectangle(300, 0, 700, 600)], tiles);
    }

    [Fact]
    public void Tiles_FourTiles_ShareBothLines() {
        var tiles = TileLayout.Tiles(4, new Size(1000, 600), 300, 400);

        Assert.Equal(
            [
                new Rectangle(0, 0, 300, 400),
                new Rectangle(300, 0, 700, 400),
                new Rectangle(0, 400, 300, 200),
                new Rectangle(300, 400, 700, 200),
            ],
            tiles);
    }

    [Fact]
    public void Tiles_OneTile_TakesTheWholeArea() {
        Assert.Equal([new Rectangle(0, 0, 1000, 600)], TileLayout.Tiles(1, new Size(1000, 600), 300, 400));
    }
}
