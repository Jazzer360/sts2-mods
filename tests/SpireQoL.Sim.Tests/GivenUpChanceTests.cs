using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// A bonus judged on the turn's outcome that ending the turn now doesn't keep in every outcome (decision #522, the owner's call of 2026-12-03): a play
/// that lowers the chance of keeping it shows it given up, with how much it lowers it, as a crossed tag's chance shows (decision #159). The owner's
/// example: Simpleton's turn's end plays your free Strike in half the outcomes, so a Strike of yours gives up Art of War's or Ripple Basin's bonus in
/// the other half: 50%. A certain loss against a certain keep stays a tag with no number.
/// </summary>
public class GivenUpChanceTests
{
    /// <summary>You with <paramref name="relic"/>, a free Strike and a free Defend in hand, and Simpleton or not.</summary>
    private static SimState Board(RelicId relic, bool simpleton)
    {
        var state = new SimState { TurnNumber = 2 };
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        if (relic == RelicId.ArtOfWar) ArtOfWarRippleBasinParityTests.WithArtOfWar(state, Who.You, attacked: false);
        else ArtOfWarRippleBasinParityTests.WithRippleBasin(state, Who.You);
        if (simpleton) state.You.Simpleton = 1;
        state.You.AutoHand = new() { ArtOfWarRippleBasinParityTests.InHand(id: 11, attack: true), ArtOfWarRippleBasinParityTests.InHand(id: 12, attack: false) };
        return state;
    }

    private static SimPlay Strike() => ArtOfWarRippleBasinParityTests.FromHand("Strike", Who.You, attack: true);

    private static SimPlay Defend() => ArtOfWarRippleBasinParityTests.FromHand("Defend", Who.You, attack: false);

    private static SourceTab? TabOf(SimState state, RelicId relic, SimPlay play, bool chances = true, TabShows shows = TabShows.GivesUp)
    {
        var tabs = new CardTabs { Chances = chances };
        tabs.Add(new[] { new TabSource(relic.Name, relic.Name, Who.You, OutcomePass: 1, Shows: shows) }, state, SimEngine.Run(state), new[] { SimEngine.Run(state, play) });
        return tabs.Tabs.GetValueOrDefault("proc:" + relic.Name);
    }

    public static TheoryData<string> Relics => new() { RelicId.ArtOfWar.Name, RelicId.RippleBasin.Name };

    [Theory]
    [MemberData(nameof(Relics))]
    public void AStrikeGivesUpTheHalfSimpletonsTurnsEndKeeps(string name)
    {
        var relic = new RelicId(name);
        // Ending now: Simpleton plays the Strike or the Defend, one each in two: the bonus kept in half the outcomes.
        var tab = TabOf(Board(relic, simpleton: true), relic, Strike());
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        Assert.Equal("50%", tab.Chance);
        // A Defend leaves Simpleton's pick as it was: nothing more given up.
        Assert.Null(TabOf(Board(relic, simpleton: true), relic, Defend()));
    }

    [Theory]
    [MemberData(nameof(Relics))]
    public void ACertainLossAgainstACertainKeepHasNoNumber(string name)
    {
        var relic = new RelicId(name);
        var tab = TabOf(Board(relic, simpleton: false), relic, Strike());
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        Assert.Null(tab.Chance);
    }

    [Fact]
    public void WithChancesOffItIsCrossedWithNoNumber()
    {
        var tab = TabOf(Board(RelicId.ArtOfWar, simpleton: true), RelicId.ArtOfWar, Strike(), chances: false);
        Assert.NotNull(tab);
        Assert.True(tab!.Crossed);
        Assert.Null(tab.Chance);
    }

    [Fact]
    public void ARowThatShowsNoBonusGivenUpShowsNone()
    {
        // The warning is on the row's side as before: a row showing only a bonus set up shows nothing for a play that lowers the chance.
        Assert.Null(TabOf(Board(RelicId.ArtOfWar, simpleton: true), RelicId.ArtOfWar, Strike(), shows: TabShows.SetsUp));
        // A row showing both: the warning in place of the bonus.
        Assert.True(TabOf(Board(RelicId.ArtOfWar, simpleton: true), RelicId.ArtOfWar, Strike(), shows: TabShows.Default)!.Crossed);
    }
}
