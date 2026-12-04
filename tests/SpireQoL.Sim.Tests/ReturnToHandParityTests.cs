using System.Text;
using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// Cards that return to your hand (Make It So, Right Hand Hand, Whistling Arrows) as a play gives them: 300 generated fights, one or two enemies at HP a hit
/// can take or not, your hand of 2 to 10 cards, arrows or none, the Skills you finished this turn, copies of each in your hand, draw, discard and exhaust
/// piles, a Regret in hand sometimes, then a play (a Defend, a Strike, a 2-cost Attack or Skill, a Skill played twice, a shot, a Skill that draws, a free
/// Skill, a Make It So): its return tabs (from the simulation's log, CardTabs.Returned), and each branch's hand after it and HP after the turn. Recorded
/// with the rule that was outside the simulator (Procs.ReturnToHand: its count of cards back added to the hand as the play resolved, its tabs whatever the
/// play did), then the cards' own hooks read from their code as card listeners (decision #549) reviewed against it: 10 scenarios changed, each the game's
/// (a play that wins the fight brings nothing back; a copy the play drew is in your hand, where Make It So's pile test skips it; a Skill played twice
/// runs each play's Late pass in turn), and the recording is now theirs (Cases/return-to-hand-parity.txt, SPIREQOL_RECORD_RETURN_TO_HAND=path writes it).
/// </summary>
public class ReturnToHandParityTests
{
    private const int Scenarios = 300;

    private static string ParityPath => Path.Combine(AppContext.BaseDirectory, "Cases", "return-to-hand-parity.txt");

    [Fact]
    public void TheReturnsAreAsReviewed()
    {
        var actual = Enumerable.Range(0, Scenarios).Select(scenario => $"{scenario} {Outcome(scenario)}").ToList();
        if (Environment.GetEnvironmentVariable("SPIREQOL_RECORD_RETURN_TO_HAND") is { Length: > 0 } recordTo)
        {
            ParityRecording.Write(recordTo, actual, ParityPath, Same);
            return;
        }
        var expected = File.ReadAllLines(ParityPath);
        Assert.Equal(expected.Length, actual.Count);
        var changed = Enumerable.Range(0, Scenarios).Where(scenario => !Same(expected[scenario], actual[scenario]))
            .Select(scenario => $"{expected[scenario]}\n  now: {actual[scenario]}").ToList();
        Assert.True(changed.Count == 0, $"the returns changed in {changed.Count} of {Scenarios} scenarios:\n{string.Join("\n", changed.Take(8))}");
    }

    [Fact]
    public void TheScenariosShowEachWay()
    {
        // The recording is only a proof where the cards come back, and where they don't: each card's tab, two at once, a full hand, a play that wins the
        // fight, and a play that brings nothing back.
        var lines = Enumerable.Range(0, Scenarios).Select(Outcome).ToList();
        Assert.Contains(lines, line => line.Contains("tabs [MakeItSo]", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("tabs [RightHandHand]", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("tabs [WhistlingArrows]", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("tabs [MakeItSo,RightHandHand]", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("tabs []", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("hand 10 ", StringComparison.Ordinal) && !line.Contains("tabs []", StringComparison.Ordinal));
    }

    /// <summary>A recorded line and the line now, compared with each part's branches as the distinct ends they have (branches that end the same may merge or not).</summary>
    private static bool Same(string recorded, string now) => Distinct(recorded) == Distinct(now);

    private static string Distinct(string line) =>
        string.Join(" || ", line.Split(" || ").Select(part => string.Join(" | ", part.Split(" | ").Distinct().Order(StringComparer.Ordinal))));

    /// <summary>A copy's profile in a pile: it listens as its class (SimDrawCard.Listens).</summary>
    private static SimDrawCard Copy(CardId card) => new(card.Name) { Listens = card.Name };

    private static readonly SimDrawCard Plain = new("plain");

    private static SimCard RegretCard => new(CardId.Regret.Name, SimCardType.Curse);

    /// <summary>A Regret in hand as the adapter reads it: it acts in hand as the turn ends.</summary>
    private static TurnEndCard RegretInHand => new(CardId.Regret.Name, "Regret", Amount: 0) { Source = RegretCard };

    /// <summary>Copies of a card class by pile, as the board has them.</summary>
    private sealed record Copies(int Hand, int Draw, int Discard, int Exhaust)
    {
        public int Total => Hand + Draw + Discard + Exhaust;
        public override string ToString() => $"{Hand}/{Draw}/{Discard}/{Exhaust}";
    }

    /// <summary>One generated fight: the board, the play, and its text.</summary>
    private sealed record Board(SimState State, SimPlay Last, string Text);

    /// <summary>A card of yours from your hand.</summary>
    private static SimPlay Card(string name, SimCardType type, int energy, int target, int draws = 0, int plays = 1, SimDrawCard? profile = null, params SimCardTag[] tags) => new()
    {
        Name = name, IsAttack = type == SimCardType.Attack, HandCard = 7, HandDelta = -1 + draws, Draws = draws, Plays = plays, PileProfile = profile ?? Plain,
        TargetId = type == SimCardType.Attack ? target : Who.None,
        Card = new SimCardPlay(new SimCard(name, type) { Energy = energy, Tags = tags.ToHashSet(), Targets = type == SimCardType.Attack ? SimPlay.Target.Single : SimPlay.Target.None },
            Who.You, type == SimCardType.Attack ? target : Who.None, PlayIndex: 0, PlayCount: plays, AutoPlay: false),
    };

    private static Board Scenario(int index)
    {
        var random = new Random(10400 + index);
        var state = new SimState { TurnNumber = 1 };
        var enemies = random.Next(1, 3);
        for (var i = 0; i < enemies; i++)
            state.Enemies.Add(new SimEnemy { Id = i, Name = $"E{i}", Hp = new[] { 5, 12, 30, 60 }[random.Next(4)], Hits = new List<int> { 6 }, Intent = new() { new(Base: 6) }, IntendsToAttack = true });
        state.You.Hp = 40;
        state.You.MaxHp = 70;
        state.You.Energy = 3;
        var hand = random.Next(2, 11);
        state.You.Arrows = random.Next(0, 3);
        var skillsBefore = random.Next(0, 6);
        var makeItSo = new Copies(Hand: random.Next(0, 2), Draw: random.Next(0, 2), Discard: random.Next(0, 3), Exhaust: random.Next(0, 2));
        var rightHandHand = new Copies(Hand: random.Next(0, 2), Draw: random.Next(0, 2), Discard: random.Next(0, 3), Exhaust: 0);
        var whistlingArrows = new Copies(Hand: random.Next(0, 2), Draw: random.Next(0, 2), Discard: random.Next(0, 3), Exhaust: 0);
        var plainDraw = random.Next(0, 5);
        var plainDiscard = random.Next(0, 4);
        var regret = random.Next(4) == 0;
        var kind = random.Next(8);
        var target = random.Next(enemies);
        // Room in your hand for the card played and the copies and Regret it holds.
        hand = Math.Max(hand, 1 + makeItSo.Hand + rightHandHand.Hand + whistlingArrows.Hand + (regret ? 1 : 0));
        state.You.HandCount = hand;
        // Your Skills finished this turn (each a card play started and finished: the turn's play counts).
        state.You.Turn = state.You.Turn
            .With(SimKeys.Plays(PlayStage.Started), skillsBefore).With(SimKeys.Plays(PlayStage.Finished), skillsBefore)
            .With(SimKeys.Plays(PlayStage.Started, SimCardType.Skill), skillsBefore).With(SimKeys.Plays(PlayStage.Finished, SimCardType.Skill), skillsBefore);
        var pile = new SimDrawPile();
        if (plainDraw > 0) pile.Rest.Add(new SimDrawGroup(Plain, plainDraw));
        if (plainDiscard > 0) pile.Discard.Add(new SimDrawGroup(Plain, plainDiscard));
        foreach (var (card, copies) in new[] { (CardId.MakeItSo, makeItSo), (CardId.RightHandHand, rightHandHand), (CardId.WhistlingArrows, whistlingArrows) })
        {
            if (copies.Draw > 0) pile.Rest.Add(new SimDrawGroup(Copy(card), copies.Draw));
            if (copies.Discard > 0) pile.Discard.Add(new SimDrawGroup(Copy(card), copies.Discard));
            if (copies.Total > 0) state.You.Cards = state.You.Cards.With(card, amount: copies.Total);
        }
        state.You.Draw = pile;
        // The copies in your hand and exhaust pile, followed there (SimPlayer.Copies).
        var held = new List<SimFollowedCopy>();
        foreach (var (card, copies) in new[] { (CardId.MakeItSo, makeItSo), (CardId.RightHandHand, rightHandHand), (CardId.WhistlingArrows, whistlingArrows) })
            for (var i = 0; i < copies.Hand; i++) held.Add(new SimFollowedCopy(Copy(card), SimCopyPile.Hand));
        for (var i = 0; i < makeItSo.Exhaust; i++) held.Add(new SimFollowedCopy(Copy(CardId.MakeItSo), SimCopyPile.Exhaust));
        state.You.Copies = held.Count > 0 ? held : null;
        state.You.ExhaustPile = makeItSo.Exhaust;
        if (regret)
        {
            state.You.TurnEndCards.Add(RegretInHand);
            state.You.Cards = state.You.Cards.With(CardId.Regret, amount: 1);
        }
        SimPlay last;
        switch (kind)
        {
            case 0:
                last = Card("Defend", SimCardType.Skill, energy: 1, target);
                last.Body.Add(ScriptBuilder.Block(baseBlock: 5));
                break;
            case 1:
                last = Card("Strike", SimCardType.Attack, energy: 1, target);
                last.Body.Add(ScriptBuilder.Attack(baseDamage: 6) with { TargetId = target });
                break;
            case 2:
                last = Card("Heavy Blade", SimCardType.Attack, energy: 2, target);
                last.Body.Add(ScriptBuilder.Attack(baseDamage: 14) with { TargetId = target });
                break;
            case 3:
            {
                var plays = 1 + random.Next(2);
                last = Card(plays == 2 ? "Big Shield twice" : "Big Shield", SimCardType.Skill, energy: 2, target, plays: plays);
                last.Body.Add(ScriptBuilder.Block(baseBlock: 8));
                break;
            }
            case 4:
                last = Card("Shot", SimCardType.Attack, energy: 1, target, tags: SimCardTag.Shoot);
                last.Body.AddRange(new SimAction[] { new ShootAction(), ScriptBuilder.Attack(baseDamage: 4, props: SimProps.Move | SimProps.FromArrow) with { TargetId = target, NeedsArrow = true }, new ImpaleAction() });
                break;
            case 5:
            {
                var draws = 1 + random.Next(2);
                last = Card($"Draw {draws}", SimCardType.Skill, energy: 1, target, draws: draws);
                last.Body.Add(new CardEventAction(CardEvent.Drawn, draws));
                break;
            }
            case 6:
                last = Card("Free Skill", SimCardType.Skill, energy: 0, target);
                last.Body.Add(ScriptBuilder.Block(baseBlock: 3));
                break;
            default:
                // A Make It So of yours from your hand where you hold one (it's an Attack: its own play brings nothing back), else a Strike.
                last = makeItSo.Hand > 0
                    ? Card(CardId.MakeItSo.Name, SimCardType.Attack, energy: 0, target, profile: Copy(CardId.MakeItSo))
                    : Card("Strike", SimCardType.Attack, energy: 1, target);
                last.Body.Add(ScriptBuilder.Attack(baseDamage: 6) with { TargetId = target });
                break;
        }
        var text = $"hand {hand} arrows {state.You.Arrows} skills {skillsBefore} enemies {string.Join(",", state.Enemies.Select(enemy => enemy.Hp))} make it so {makeItSo} right hand hand {rightHandHand} " +
                   $"whistling arrows {whistlingArrows} plain {plainDraw}/{plainDiscard}{(regret ? " regret" : "")} then {last.Name}";
        return new Board(state, last, text);
    }

    /// <summary>One generated fight: the play, its return tabs, each branch's hand after the play, and each branch's HP after the turn.</summary>
    private static string Outcome(int index)
    {
        var board = Scenario(index);
        var text = new StringBuilder(board.Text + ": ");
        var outcome = SimEngine.Run(board.State.Clone(), board.Last);
        text.Append($"tabs [{string.Join(",", CardTabs.Returned(new[] { outcome }).Select(returned => returned.Card))}]");
        SimEngine.RunScriptTo(board.State.Clone(), SimScript.Of(board.Last), out var played, out _);
        text.Append(" || ").Append(string.Join(" | ", played.Select(branch => $"hand {branch.You.HandCount}{(branch.Unmodelled != null ? " ?" + branch.Unmodelled : "")}")));
        text.Append(" || ").Append(string.Join(" | ", outcome.Branches.Select(branch => $"hp {branch.You.Hp}{(branch.Unmodelled != null ? " ?" + branch.Unmodelled : "")}")));
        return text.ToString();
    }
}
