using RemoteMe.Core.Sessions;

namespace RemoteMe.Tests.Sessions;

public sealed class SessionTilesTests {
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();
    private static readonly Guid D = Guid.NewGuid();

    [Theory]
    [InlineData(null, 1)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 1)]
    [InlineData(4, 4)]
    [InlineData(9, 1)]
    public void Empty_TakesOnlyTheCountsTheMenuOffers(int? stored, int expected) {
        var tiles = SessionTiles.Empty(stored);

        Assert.Equal(expected, tiles.Count);
        Assert.Equal(0, tiles.Focused);
        Assert.All(Enumerable.Range(0, tiles.Count), i => Assert.Null(tiles[i]));
    }

    [Fact]
    public void Show_PutsAConnectionIntoTheFocusedTile() {
        var tiles = SessionTiles.Empty(2).Show(A).Focus(1).Show(B);

        Assert.Equal(new Guid?[] { A, B }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
    }

    [Fact]
    public void Show_AConnectionInAnotherTile_FocusesThatTile() {
        var tiles = SessionTiles.Empty(2).Show(A).Focus(1).Show(B).Show(A);

        Assert.Equal(new Guid?[] { A, B }, Connections(tiles));
        Assert.Equal(0, tiles.Focused);
    }

    [Fact]
    public void Show_ReplacesTheConnectionOfTheFocusedTile() {
        var tiles = SessionTiles.Empty(1).Show(A).Show(B);

        Assert.Equal(new Guid?[] { B }, Connections(tiles));
    }

    [Fact]
    public void Show_GoesIntoAnEmptyTile_WhenTheFocusedTileIsTaken() {
        var tiles = SessionTiles.Empty(2).Show(A).Show(B);

        Assert.Equal(new Guid?[] { A, B }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
    }

    [Fact]
    public void Show_TakesTheFirstEmptyTile() {
        var tiles = SessionTiles.Empty(4).Show(A).Show(B).Focus(0).Show(C);

        Assert.Equal(new Guid?[] { A, B, C, null }, Connections(tiles));
        Assert.Equal(2, tiles.Focused);
    }

    [Fact]
    public void Show_PrefersTheFocusedTile_WhenItIsEmpty() {
        var tiles = SessionTiles.Empty(4).Show(A).Focus(3).Show(B);

        Assert.Equal(new Guid?[] { A, null, null, B }, Connections(tiles));
        Assert.Equal(3, tiles.Focused);
    }

    [Fact]
    public void Show_TakesATileWhoseConnectionIsNotBusy() {
        var tiles = SessionTiles.Empty(2).Show(A).Show(B).Focus(0).Show(C, id => id == A);

        Assert.Equal(new Guid?[] { A, C }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
    }

    [Fact]
    public void Show_ReplacesTheFocusedTile_WhenEveryTileIsBusy() {
        var tiles = SessionTiles.Empty(2).Show(A).Show(B).Focus(0).Show(C, _ => true);

        Assert.Equal(new Guid?[] { C, B }, Connections(tiles));
        Assert.Equal(0, tiles.Focused);
    }

    [Fact]
    public void Next_NamesTheTileTheNextConnectionGoesInto() {
        var tiles = SessionTiles.Empty(4).Show(A).Show(B);

        Assert.Equal(2, tiles.Next());
        Assert.Equal(1, tiles.Next(id => id == A));
        Assert.Equal(2, tiles.Focus(2).Next());
    }

    [Fact]
    public void WithCount_MoreTiles_TakeTheOpenSessionsNoTileShows() {
        var tiles = SessionTiles.Empty(1).Show(B).WithCount(4, [A, B, C]);

        Assert.Equal(new Guid?[] { B, A, C, null }, Connections(tiles));
        Assert.Equal(0, tiles.Focused);
    }

    [Fact]
    public void WithCount_FewerTiles_KeepTheFocusedConnection() {
        var tiles = Four().Focus(2).WithCount(2, []);

        Assert.Equal(new Guid?[] { A, C }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
    }

    [Fact]
    public void WithCount_OneTile_ShowsTheFocusedConnection() {
        var tiles = Four().Focus(3).WithCount(1, [A, B, C, D]);

        Assert.Equal(new Guid?[] { D }, Connections(tiles));
        Assert.Equal(0, tiles.Focused);
    }

    [Fact]
    public void WithCount_FewerTiles_FromAnEmptyFocusedTile_KeepTheFirstTiles() {
        var tiles = SessionTiles.Empty(4).Show(A).Focus(1).Show(B).Focus(3).WithCount(2, []);

        Assert.Equal(new Guid?[] { A, B }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
    }

    [Fact]
    public void WithCount_FewerTiles_FillAnEmptyKeptTileWithASessionThatLostItsTile() {
        var tiles = SessionTiles.Empty(4).Show(A).Focus(2).Show(C).Focus(0).WithCount(2, [A, C]);

        Assert.Equal(new Guid?[] { A, C }, Connections(tiles));
        Assert.Equal(0, tiles.Focused);
    }

    [Fact]
    public void Keep_EmptiesTheTilesOfDeletedConnections() {
        var tiles = Four().Focus(1).Keep(new HashSet<Guid> { A, C });

        Assert.Equal(new Guid?[] { A, null, C, null }, Connections(tiles));
        Assert.Equal(1, tiles.Focused);
        Assert.Null(tiles.FocusedConnection);
    }

    private static SessionTiles Four() =>
        SessionTiles.Empty(4).Show(A).Focus(1).Show(B).Focus(2).Show(C).Focus(3).Show(D).Focus(0);

    private static Guid?[] Connections(SessionTiles tiles) => [.. Enumerable.Range(0, tiles.Count).Select(i => tiles[i])];
}
