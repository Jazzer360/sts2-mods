using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// What runs on every hit, for every listener, makes nothing it doesn't use (decision #516): the performance scenarios count a search's bytes as a whole,
/// and these hold the paths that showed up most in the traces one by one.
/// </summary>
public class HotPathAllocationTests
{
    private static long BytesOf(Action action)
    {
        // Warm up: the first calls' JIT and statics. Twice: the first builds a state's listeners and the second is the first to find them kept (decision
        // #626), whose path makes a one-time allocation of its own the first time a thread takes it.
        action();
        action();
        var before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    /// <summary>
    /// A read model is told every hook inside a hit and a death, answering it or not (SimEngine.Damage tells every listener): one whose code doesn't
    /// answer it makes nothing (it made a list of the one state and an enumerator over it each time: a third of the golden fights' bytes).
    /// </summary>
    [Fact]
    public void AHookAReadModelsCodeDoesntAnswerMakesNothingInsideAHit()
    {
        var model = new ReadModel(ReadModelsFile.StopsBurns); // its code answers ModifyHpLostAfterOstyLate alone
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        var hit = new DamageEvent(Who.You, Target: 0, SimProps.None, Card: null, Total: 5, Blocked: 0, Unblocked: 5, Killed: false);
        var damage = new DamageCtx(Who.You, Target: 0, SimProps.None, Card: null, Play: null);
        var bytes = BytesOf(() =>
        {
            model.BeforeDamageReceived(state, Who.You, damage, amount: 5);
            model.AfterDamageGiven(state, Who.You, hit);
            model.AfterDamageReceived(state, Who.You, hit);
            model.AfterBlockBroken(state, Who.You, target: 0, breaker: Who.You);
            model.AfterCurrentHpChanged(state, Who.You, creature: 0, delta: -5);
            model.AfterDeath(state, Who.You, dead: 0, removalPrevented: false);
        });
        Assert.Equal(0, bytes);
    }

    /// <summary>
    /// A set's part of the branch key is its own key, worked out once (decision #518): the same entries in the same order give the same number, and a
    /// difference in any entry's amount, data or place gives another, as the entries hashed one by one into the state's key did. A state's key tells
    /// two branches apart by a set the same way.
    /// </summary>
    [Fact]
    public void ASetsKeyIsItsEntriesInOrder()
    {
        var set = PowerSet.Empty.With(PowerId.Strength, amount: 2).With(PowerId.Vulnerable, amount: 1, data: 3);
        Assert.Equal(set.Digest, PowerSet.Empty.With(PowerId.Strength, amount: 2).With(PowerId.Vulnerable, amount: 1, data: 3).Digest);
        Assert.NotEqual(set.Digest, set.With(PowerId.Strength, amount: 3).Digest);
        Assert.NotEqual(set.Digest, set.With(PowerId.Vulnerable, amount: 1, data: 4).Digest);
        Assert.NotEqual(set.Digest, PowerSet.Empty.With(PowerId.Vulnerable, amount: 1, data: 3).With(PowerId.Strength, amount: 2).Digest);
        Assert.NotEqual(0, PowerSet.Empty.Digest);
        Assert.Equal(set.Digest, set.Digest);

        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        state.You.Powers = set;
        var other = state.Clone();
        Assert.Equal(state.Key(), other.Key());
        other.You.Powers = set.With(PowerId.Strength, amount: 3);
        Assert.NotEqual(state.Key(), other.Key());
    }

    /// <summary>
    /// A draw pile's part of the branch key is its own key, kept with its lists' counts (decision #519): the same profiles give the same key in another
    /// pile, the discard pile's in any order, and a pile still being built when it's first keyed (a test's, the adapter's) is keyed again once it grows.
    /// </summary>
    [Fact]
    public void ADrawPilesKeyIsItsProfilesWorkedOutAgainOnceItGrows()
    {
        var plain = new SimDrawCard("plain");
        var other = new SimDrawCard("other");
        static SimState With(SimDrawPile pile)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
            state.You.Draw = pile;
            return state;
        }
        var state = With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2) } });
        var first = state.Key();
        Assert.Equal(first, state.Key());
        Assert.Equal(first, With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2) } }).Key());
        Assert.NotEqual(first, With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 3) } }).Key());
        state.You.Draw!.Rest.Add(new SimDrawGroup(other, Count: 1));
        Assert.NotEqual(first, state.Key());
        Assert.Equal(With(new SimDrawPile { Rest = { new SimDrawGroup(plain, Count: 2), new SimDrawGroup(other, Count: 1) } }).Key(), state.Key());
        Assert.Equal(
            With(new SimDrawPile { Discard = { new SimDrawGroup(plain, Count: 1), new SimDrawGroup(other, Count: 2) } }).Key(),
            With(new SimDrawPile { Discard = { new SimDrawGroup(other, Count: 2), new SimDrawGroup(plain, Count: 1) } }).Key());
    }

    /// <summary>
    /// A hook told to listeners that leave its one branch one makes nothing for each listener (decision #541): only the list of the one branch it
    /// returns, the same with one listener as with four. A closure over the hook's own locals was made as it started and for every listener.
    /// </summary>
    [Fact]
    public void AHookOnOneBranchMakesNothingForEachListener()
    {
        static SimState With(int listeners)
        {
            var state = new SimState();
            for (var id = 0; id < listeners; id++)
            {
                var enemy = new SimEnemy { Id = id, Name = $"E{id}", Hp = 20 };
                enemy.Powers = enemy.Powers.With(PowerId.Sandpit, 4);
                state.Enemies.Add(enemy);
            }
            return state;
        }
        var kept = new SimState[1];
        Func<SimModel, int, SimState, IEnumerable<SimState>> unchanged = (_, _, branch) =>
        {
            kept[0] = branch;
            return kept;
        };
        long BytesFor(SimState state) => BytesOf(() => SimEngine.Hook(state, nameof(SimModel.AfterSideTurnStartLate), unchanged));
        var one = BytesFor(With(listeners: 1));
        Assert.Equal(one, BytesFor(With(listeners: 4)));
        Assert.True(one <= 32, $"{one} bytes for a hook on one branch: only the list of that branch it returns (32)");
    }

    /// <summary>
    /// A step of a search makes only the list of the branches it leaves (decision #542): its merge table is taken only once a second branch comes and
    /// kept for the set's next step, a list a step returns is merged as it stands, and the list for a step that returns something else is kept too.
    /// The branches still merge as before.
    /// </summary>
    [Fact]
    public void AStepMakesOnlyTheListOfItsBranches()
    {
        static SimState Branch(int hp)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
            state.You.Hp = hp;
            return state;
        }
        var kept = new SimState[1];
        Func<SimState, IEnumerable<SimState>> same = branch =>
        {
            kept[0] = branch;
            return kept;
        };
        static IEnumerable<SimState> Walked(SimState branch)
        {
            yield return branch;
        }
        Func<SimState, IEnumerable<SimState>> walked = Walked;
        var single = new SimEngine.BranchSet(Branch(hp: 30));
        Assert.Equal(BytesOf(() => GC.KeepAlive(new List<SimState>(1))), BytesOf(() => single.Each(same)));
        var three = new SimEngine.BranchSet(Branch(hp: 30)) { States = { Branch(hp: 31), Branch(hp: 32) } };
        var listOfThree = BytesOf(() => GC.KeepAlive(new List<SimState>(3)));
        Assert.Equal(listOfThree, BytesOf(() => three.Each(same)));
        // A walked step makes its iterator (the step's own) and nothing else of Each's.
        Assert.Equal(listOfThree + BytesOf(() => GC.KeepAlive(Walked(three.States[0]))) * 3, BytesOf(() => three.Each(walked)));
        // Identical branches still merge, both shares of the rolls kept.
        var twins = new SimEngine.BranchSet(Branch(hp: 30)) { States = { Branch(hp: 30), Branch(hp: 31) } };
        foreach (var state in twins.States) state.Weight = 1.0 / 3;
        twins.Each(same);
        Assert.Equal(2, twins.States.Count);
        Assert.Equal(2.0 / 3, twins.States[0].Weight, precision: 12);
    }

    /// <summary>
    /// A chain's merge (Then, a hook's listeners, a read model's steps and loops) keys its first eight branches in place and makes a table only past
    /// them (decision #561): branches merge exactly as a table merges them, each kept in the place it first came, the identical ones after it added to
    /// it with their shares of the rolls, whether a few come or many.
    /// </summary>
    [Fact]
    public void AChainMergesItsBranchesAsATableDoes()
    {
        static SimState Branch(int hp, double weight)
        {
            var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
            state.You.Hp = hp;
            state.Weight = weight;
            return state;
        }
        foreach (var distinct in new[] { 1, 2, 8, 9, 20 })
        {
            var count = distinct * 3;
            var hps = Enumerable.Range(0, count).Select(place => 30 + place * 7 % distinct).ToList();
            var expected = hps.GroupBy(hp => hp).Select(group => (Hp: group.Key, Weight: group.Count() / (double)count)).ToList();

            var merged = SimEngine.Merged(hps.Select(hp => Branch(hp, weight: 1.0 / count)).ToList());
            Assert.Equal(expected.Select(entry => entry.Hp), merged.Select(state => state.You.Hp));
            for (var i = 0; i < expected.Count; i++) Assert.Equal(expected[i].Weight, merged[i].Weight, precision: 12);

            // The same branches coming from three chained branches, a third each.
            var chained = SimEngine.Then(new[] { 0, 1, 2 }.Select(part => Branch(hp: part, weight: 1.0)),
                start => hps.Skip(start.You.Hp * distinct).Take(distinct).Select(hp => Branch(hp, weight: 1.0 / count)).ToList());
            Assert.Equal(merged.Select(state => state.You.Hp), chained.Select(state => state.You.Hp));
            for (var i = 0; i < expected.Count; i++) Assert.Equal(expected[i].Weight, chained[i].Weight, precision: 12);
        }
    }

    /// <summary>
    /// The key's lists in any order (decision #629: the hand's lists, the cards acting as they're exhausted, the cards a draw recorded) are sorted on
    /// the stack as the key is made: a key makes nothing for them. Each made an iterator, a sort and their arrays with LINQ on every key where set.
    /// </summary>
    [Fact]
    public void AKeysListsInAnyOrderMakeNothing()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        state.You.AutoHand = new List<SimHandCard> { HandCard(id: 3, name: "Strike", cost: 1), HandCard(id: 1, name: "Bash", cost: 2), HandCard(id: 2, name: "Strike", cost: 1) };
        state.You.UnplayableHand = new List<SimHandCard> { HandCard(id: 5, name: "Wound", cost: 0), HandCard(id: 4, name: "Dazed", cost: 0) };
        state.You.ExhaustingInHand = new List<ExhaustingCard>
        {
            new(HandCard: 6, Energy: 2, SimCardType.Skill, SimExhaustTimes.Once), new(HandCard: 7, Energy: 1, SimCardType.Attack, SimExhaustTimes.PlayCount, Replays: 1),
        };
        state.DrawRecord = new List<(SimDrawCard, int)> { (new SimDrawCard("b"), 8), (new SimDrawCard("a") { LocalCost = 0 }, 9) };
        Assert.Equal(0, BytesOf(() => state.Key()));
    }

    /// <summary>
    /// The key's lists in any order are sorted as the LINQ sorts sorted them (decision #629), so a key is the number it was: every order of a list, ties
    /// and copies among it, a list past what's sorted on the stack. A state's key stays the same in any order of its hand.
    /// </summary>
    [Fact]
    public void AKeysListsInAnyOrderKeyAsTheirLinqSortDid()
    {
        var random = new Random(138);
        foreach (var count in new[] { 0, 1, 2, 5, 10, KeyOrder.OnStack, KeyOrder.OnStack + 8 })
            for (var round = 0; round < 20; round++)
            {
                var hand = Enumerable.Range(0, count).Select(place => HandCard(id: place + 1, name: random.Next(3) == 0 ? "Bash" : "Strike", cost: random.Next(3))).ToList();
                var handReference = new BranchKey();
                foreach (var cardKey in hand.Select(handCard => handCard.Key).OrderBy(cardKey => cardKey.Digest)) handReference.Add(cardKey.GetHashCode());
                var handKey = new BranchKey();
                KeyOrder.HashHand(hand, ref handKey);
                Assert.Equal(handReference.Value, handKey.Value);

                var exhausting = Enumerable.Range(0, count).Select(place => new ExhaustingCard(HandCard: place, Energy: random.Next(3), (SimCardType)random.Next(1, 3),
                    (SimExhaustTimes)random.Next(3), Replays: random.Next(2))).ToList();
                var exhaustingReference = new BranchKey();
                foreach (var card in exhausting.OrderBy(card => card.Energy).ThenBy(card => card.Type).ThenBy(card => card.Times).ThenBy(card => card.Replays))
                {
                    exhaustingReference.Add(card.Energy); exhaustingReference.Add((int)card.Type + 8 * (int)card.Times);
                    if (card.Replays != 0) exhaustingReference.Add(card.Replays);
                }
                var exhaustingKey = new BranchKey();
                KeyOrder.HashExhausting(exhausting, ref exhaustingKey);
                Assert.Equal(exhaustingReference.Value, exhaustingKey.Value);

                var drawn = Enumerable.Range(0, count).Select(place => (new SimDrawCard(random.Next(4).ToString()) { LocalCost = random.Next(3) == 0 ? null : random.Next(3) }, -1001 - place)).ToList();
                var drawnReference = new BranchKey();
                foreach (var cardHash in drawn.Select(draw => draw.Item1.Key.GetHashCode() * 31 + (draw.Item1.LocalCost ?? -1)).Order()) drawnReference.Add(cardHash);
                var drawnKey = new BranchKey();
                KeyOrder.HashDrawRecord(drawn, ref drawnKey);
                Assert.Equal(drawnReference.Value, drawnKey.Value);
            }

        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        state.You.AutoHand = new List<SimHandCard> { HandCard(id: 1, name: "Strike", cost: 1), HandCard(id: 2, name: "Bash", cost: 2), HandCard(id: 3, name: "Strike", cost: 1) };
        var reordered = state.Clone();
        reordered.You.AutoHand = new List<SimHandCard> { HandCard(id: 3, name: "Strike", cost: 1), HandCard(id: 1, name: "Strike", cost: 1), HandCard(id: 2, name: "Bash", cost: 2) };
        Assert.Equal(state.Key(), reordered.Key());
        var other = state.Clone();
        other.You.AutoHand = new List<SimHandCard> { HandCard(id: 1, name: "Strike", cost: 1), HandCard(id: 2, name: "Bash", cost: 2), HandCard(id: 3, name: "Strike", cost: 0) };
        Assert.NotEqual(state.Key(), other.Key());
    }

    private static SimHandCard HandCard(int id, string name, int cost) => new() { Id = id, Name = name, Cost = cost, IsAttack = true };

    /// <summary>
    /// A block gain no relic or power listens to tells no hook (decision #561): it makes only the list of its one branch. Every block gain told
    /// AfterBlockGained once Juggernaut and Beacon of Hope were read from their code (decision #559), its listeners or none.
    /// </summary>
    [Fact]
    public void ABlockGainNoOneListensToMakesOnlyItsOneBranch()
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 0, Name = "E0", Hp = 20 } } };
        var bytes = BytesOf(() => GC.KeepAlive(SimEngine.GainBlock(state, amount: 5, log: null)));
        Assert.True(bytes <= 32, $"{bytes} bytes for a block gain no one listens to: only the list of its branch (32)");
        Assert.Equal(15, state.You.Block); // three gains: BytesOf's two warm-ups and the one measured
    }
}
