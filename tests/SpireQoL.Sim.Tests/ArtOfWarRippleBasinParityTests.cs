using System.Globalization;
using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Art of War and Ripple Basin as a fight gives them: 300 generated fights, you with one or both (Art of War's energy next turn and Ripple Basin's 4
/// block as your turn ends, each given up by an Attack of yours this turn), sometimes an Attack already played, sometimes a teammate, sometimes
/// Stampede with a Strike in hand or Simpleton with a free Strike and a free Defend (a card each auto-plays as your turn ends, which both relics
/// count), sometimes an enemy a Strike kills, a play or two before (your Strike, your Defend, a teammate's Strike), then the last (your Strike, your
/// Defend, a Strike played twice, an auto-played Strike, a teammate's Strike). Their tabs by the rules the game shows them by (CardTabs), each branch's
/// Art of War flag and the enemy after the last play, and your block and what you take as the turn ends, are written out. Recorded with their tabs
/// decided by the play (decision #239: Cases/art-of-war-ripple-basin-parity.txt, SPIREQOL_RECORD_ART_OF_WAR=path writes it). Judged on the turn's
/// outcome since (decision #512), the simulation is the same in every scenario and the tabs too, but the reviewed ones (Reviewed). Since decision
/// #522 a play that lowers the chance of keeping a bonus that ending now keeps in some outcomes only shows how much it lowers it.
/// </summary>
public class ArtOfWarRippleBasinParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "art-of-war-ripple-basin-parity.txt");

    /// <summary>
    /// Why the tabs of a scenario changed on purpose, from its board (decision #512), or null: the play wins the fight (no turn's end or next turn, so
    /// nothing to give up, where the play's own Attack gave it up); or Stampede or Simpleton plays a card as your turn ends, which counts too (the
    /// owner's example: where the turn's end plays an Attack anyway in every outcome, ending now doesn't keep the bonus, so the play isn't crossed;
    /// where it plays one in half the outcomes (Simpleton's pick), a play that gives the bonus up in the other half too is crossed with that half's
    /// 50%, decision #522; where the play gives you Stampede or Simpleton with a Strike in hand, its turn's end gives the bonus up, in every outcome or
    /// with the chance Simpleton picks the Strike).
    /// </summary>
    private static string? Reviewed(string line) =>
        line.Contains(" lethal", StringComparison.Ordinal) ? "the play wins the fight: no turn's end or next turn comes, so nothing is given up"
        : line.Contains(" Stampede", StringComparison.Ordinal) ? "Stampede's Strike played as your turn ends gives the bonus up: judged on the turn's outcome"
        : line.Contains(" Simpleton", StringComparison.Ordinal)
            ? "Simpleton's pick as your turn ends is the Strike in half the outcomes: judged on the turn's outcome, a play giving up the other half shows that half"
        : null;

    [Fact]
    public void TheFightIsWhatThePlaysDecidedTabsGave()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_ART_OF_WAR") is { Length: > 0 } recordTo)
        {
            // A scenario whose turn went the same keeps its recorded line, its tabs the ones decided by the play that the reviewed differences are held to.
            ParityRecording.Write(recordTo, actual, ParityPath, same: (recorded, now) => TurnOutcomeParity.Done(recorded) == TurnOutcomeParity.Done(now));
            return;
        }
        var reviewed = TurnOutcomeParity.Hold(actual, ParityPath, Reviewed);
        // Each reviewed change is one of its kinds, and each happens: a winning play loses its tabs; a Stampede board whose turn's end plays an Attack
        // anyway loses them; a Simpleton board's Strike shows the half it gives up (decision #522: crossed where the play recorded was, by its 50%);
        // your Stampede gains a crossed tab, your Simpleton one with its chance.
        static string Tabs(string line) => line[..line.IndexOf("| ", StringComparison.Ordinal)];
        static bool Tabbed(string line) => Tabs(line).Contains("proc:", StringComparison.Ordinal);
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("the play wins", StringComparison.Ordinal) && !Tabbed(difference.Now));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("Stampede", StringComparison.Ordinal) && !Tabbed(difference.Now) && !difference.Now.Contains("Your Stampede", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Why.StartsWith("Simpleton", StringComparison.Ordinal) && difference.Now.Contains("then Your Strike:", StringComparison.Ordinal)
            && Tabs(difference.Recorded).Contains(" crossed;", StringComparison.Ordinal) && Tabs(difference.Now).Contains(" crossed chance 50%;", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Now.Contains("then Your Stampede: proc:", StringComparison.Ordinal) && difference.Now.Contains("crossed;", StringComparison.Ordinal));
        Assert.Contains(reviewed, difference => difference.Now.Contains("then Your Simpleton: proc:", StringComparison.Ordinal) && difference.Now.Contains("crossed chance 50%", StringComparison.Ordinal));
        // None gains a tab but by a power the play gives; on a Simpleton board, ending now keeps the bonus in half the outcomes, so no play there gives
        // up more than that half: never a certain crossed tag.
        Assert.All(reviewed.Where(difference => Tabbed(difference.Now) && !Tabbed(difference.Recorded)), difference => Assert.Matches("then Your (Stampede|Simpleton):", difference.Now));
        Assert.All(reviewed.Where(difference => difference.Why.StartsWith("Simpleton", StringComparison.Ordinal)),
            difference => Assert.DoesNotContain(" crossed;", Tabs(difference.Now), StringComparison.Ordinal));
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where the relics act: each one's crossed tab on your Attack with none played before, none on your Defend.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        foreach (var relic in new[] { RelicId.ArtOfWar, RelicId.RippleBasin })
        {
            Assert.Contains(lines, line => line.Contains(relic.Name, StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal)
                && line.Contains($"proc:{relic.Name} crossed", StringComparison.Ordinal));
            Assert.Contains(lines, line => line.Contains(relic.Name, StringComparison.Ordinal) && line.Contains("then Your Defend:", StringComparison.Ordinal)
                && !line.Contains($"proc:{relic.Name}", StringComparison.Ordinal));
        }
        Assert.Contains(lines, line => line.Contains(" attacked", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(" Stampede", StringComparison.Ordinal) && !line.Contains(" attacked", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(" Simpleton", StringComparison.Ordinal) && !line.Contains(" attacked", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(" lethal", StringComparison.Ordinal) && line.Contains("then Your Strike:", StringComparison.Ordinal));
    }

    /// <summary>A Strike or a Defend played from its owner's hand (or auto-played, or twice).</summary>
    internal static SimPlay FromHand(string name, int owner, bool attack, int plays = 1, bool autoPlay = false)
    {
        var target = attack ? 0 : Who.None;
        var play = new SimPlay
        {
            Name = name, TargetId = target, HandCard = 1, HandDelta = owner == Who.You ? -1 : 0, IsAttack = attack, Plays = plays, AutoPlay = autoPlay,
        };
        play.Card = new SimCardPlay(new SimCard(name, attack ? SimCardType.Attack : SimCardType.Skill) { Energy = 1 }, owner, Target: target, PlayIndex: 0, PlayCount: plays,
            AutoPlay: autoPlay);
        if (attack) play.Body.Add(new AttackAction(Hits: 1, SimPlay.Target.Single, new DamageSpec(Base: 6, SimProps.Move)));
        else play.Body.Add(new GainBlockAction(Times: 1, Base: 5, SimProps.Move));
        return play;
    }

    /// <summary>
    /// Your Power giving you Stampede or Simpleton 1 (StampedePower: a random Attack of your hand auto-played as your turn ends; SimpletonPower: a
    /// random card among your cheapest).
    /// </summary>
    private static SimPlay PowerCard(string name, PowerId power)
    {
        var play = new SimPlay { Name = name, TargetId = Who.None, HandCard = 1, HandDelta = -1 };
        play.Card = new SimCardPlay(new SimCard(name, SimCardType.Power) { Energy = 1 }, Who.You, Target: Who.None, PlayIndex: 0, PlayCount: 1, AutoPlay: false);
        play.Body.Add(new ApplyPowerAction(power, Amount: 1) { To = ApplyPowerAction.Where.You });
        return play;
    }

    /// <summary>A card in your hand an auto-play at your turn's end can pick, free.</summary>
    internal static SimHandCard InHand(int id, bool attack)
    {
        var play = FromHand(attack ? "Auto-played Strike" : "Auto-played Defend", Who.You, attack);
        play.HandCard = id;
        return new SimHandCard { Id = id, Name = attack ? "Strike" : "Defend", IsAttack = attack, Cost = 0, LocalCost = 0, Plays = { play } };
    }

    /// <summary>Art of War on a player, as the adapter reads it: its Energy and its own flag of an Attack played this turn.</summary>
    internal static void WithArtOfWar(SimState state, int owner, bool attacked)
    {
        var player = state.MutablePlayer(owner);
        player.Relics = player.Relics.With(RelicId.ArtOfWar, amount: 0, data: (int)RelicUse.Armed);
        state.Vars[$"{owner}:{RelicId.ArtOfWar.Name}:Energy"] = 1;
        SimEngine.SetField(state, owner, RelicId.ArtOfWar.Name + ".AnyAttacksPlayedThisTurn", attacked ? 1 : 0);
    }

    /// <summary>Ripple Basin on a player, as the adapter reads it: its Block (4, unpowered).</summary>
    internal static void WithRippleBasin(SimState state, int owner)
    {
        var player = state.MutablePlayer(owner);
        player.Relics = player.Relics.With(RelicId.RippleBasin, amount: 4, data: 0);
        state.Vars[$"{owner}:{RelicId.RippleBasin.Name}:Block"] = 4;
        state.Vars[$"{owner}:{RelicId.RippleBasin.Name}:Block.Props"] = (int)SimProps.Unpowered;
    }

    /// <summary>An Attack of a player's already played this turn: the fight's log.</summary>
    internal static void Attacked(SimState state, int owner)
    {
        var player = state.MutablePlayer(owner);
        player.Turn = SimKeys.CountPlay(SimKeys.CountPlay(player.Turn, PlayStage.Started, SimCardType.Attack, new HashSet<SimCardTag>()),
            PlayStage.Finished, SimCardType.Attack, new HashSet<SimCardTag>());
    }

    /// <summary>One generated fight: its board, the plays before the last, and the last.</summary>
    private static (SimState State, string On, List<SimPlay> Before, SimPlay Last) Scenario(int index)
    {
        var random = new Random(9500 + index);
        var state = new SimState { TurnNumber = random.Next(1, 4) };
        var lethal = random.Next(5) == 0;
        state.Enemies.Add(new SimEnemy { Id = 0, Name = "E0", Hp = lethal ? 5 : 80, Hits = new List<int> { 9 }, Intent = new() { new(Base: 9) }, IntendsToAttack = true });
        state.You.Hp = 60;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        state.You.HandCount = 6;
        var relics = random.Next(3);
        var attacked = random.Next(4) == 0;
        if (attacked) Attacked(state, Who.You);
        if (relics != 1) WithArtOfWar(state, Who.You, attacked);
        if (relics != 0) WithRippleBasin(state, Who.You);
        var teammates = random.Next(3) == 0 ? 1 : 0;
        for (var i = 0; i < teammates; i++) state.Teammates.Add(new SimPlayer { Hp = 40, MaxHp = 60, HandCount = 4, Energy = 2 });
        var autoPlay = random.Next(5);
        if (autoPlay == 0)
        {
            state.You.Stampede = 1;
            state.You.AutoHand = new() { InHand(id: 11, attack: true) };
        }
        else if (autoPlay == 1)
        {
            state.You.Simpleton = 1;
            state.You.AutoHand = new() { InHand(id: 11, attack: true), InHand(id: 12, attack: false) };
        }
        else if (autoPlay == 2) state.You.AutoHand = new() { InHand(id: 11, attack: true), InHand(id: 12, attack: false) };
        SimPlay Before() => random.Next(teammates > 0 ? 3 : 2) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your Defend", Who.You, attack: false),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        // Before the last: none at a board a Strike kills (PlayedBoard.After holds one board).
        var before = lethal ? new List<SimPlay>() : Enumerable.Range(0, random.Next(0, 3)).Select(_ => Before()).ToList();
        var last = random.Next(teammates > 0 ? 7 : 6) switch
        {
            0 => FromHand("Your Strike", Who.You, attack: true),
            1 => FromHand("Your Defend", Who.You, attack: false),
            2 => FromHand("Your Strike twice", Who.You, attack: true, plays: 2),
            3 => FromHand("Your auto-played Strike", Who.You, attack: true, autoPlay: true),
            4 => PowerCard("Your Stampede", PowerId.Stampede),
            5 => PowerCard("Your Simpleton", PowerId.Simpleton),
            _ => FromHand("Teammate's Strike", Who.Teammate(teammateIndex: 0), attack: true),
        };
        var on = (relics == 1 ? "" : " ArtOfWar") + (relics == 0 ? "" : " RippleBasin") + (attacked ? " attacked" : "") + (teammates > 0 ? " teammate" : "")
            + (autoPlay == 0 ? " Stampede" : autoPlay == 1 ? " Simpleton" : autoPlay == 2 ? " Strike and Defend in hand" : "") + (lethal ? " lethal" : "");
        return (state, $"turn {state.TurnNumber}{on}", before, last);
    }

    /// <summary>Art of War's own flag of an Attack played this turn, in a branch (- without it).</summary>
    private static string FlagOf(SimState branch) =>
        branch.You.Relics.Has(RelicId.ArtOfWar) ? branch.You.Fields[RelicId.ArtOfWar.Name + ".AnyAttacksPlayedThisTurn"].ToString(CultureInfo.InvariantCulture) : "-";

    /// <summary>One generated fight: the plays, the last play's tabs, each branch after the play, and your block and what you take, as text.</summary>
    private static string Outcome(int index)
    {
        var (start, on, before, last) = Scenario(index);
        var state = PlayedBoard.After(start, before);
        var text = new StringBuilder($"{on}: " + string.Join(", ", before.Select(play => play.Name)) + " then " + last.Name + ": ");
        var outcome = SimEngine.Run(state, last);
        var baseline = SimEngine.Run(state);
        var sources = state.You.Relics.Items.Select(relic => new TabSource(relic.Name.Name, relic.Name.Name, Who.You, OutcomePass: 1, Shows: TabRowsFile.ShowsOf(relic.Name.Name))).ToList();
        var tabs = new CardTabs { Indirect = index % 2 == 0, Chances = true, ProcNumbers = true };
        tabs.Add(sources, state, baseline, new[] { outcome });
        foreach (var tab in tabs.Tabs.Values)
            text.Append($"{tab.Key} {(tab.Crossed ? "crossed" : "plain")}{(tab.Chance != null ? " chance " + tab.Chance : "")}; ");
        text.Append("| ");
        SimEngine.RunScriptTo(state, SimScript.Of(last), out var played, out _);
        foreach (var branch in played) text.Append($"flag {FlagOf(branch)} enemies {string.Join(" ", branch.Enemies.Select(enemy => enemy.Hp))} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        text.Append("| ");
        foreach (var branch in outcome.Branches) text.Append($"taken {branch.Taken} share {branch.Weight.ToString("0.####", CultureInfo.InvariantCulture)}; ");
        if (outcome.Branches.FirstOrDefault(branch => branch.Unmodelled != null)?.Unmodelled is { } why) text.Append(" ?" + why);
        return text.ToString();
    }
}
