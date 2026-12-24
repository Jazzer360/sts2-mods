using Xunit;

namespace SpireQoL.Sim.Tests;

/// <summary>
/// The ways of picking EqualPicks leaves out in one walk (decision #902) are the ones comparing every way with every other leaves out, one at a time
/// (decision #443's own reading, kept here as the other side): on generated trees of picks and rolls, the same branches stay with the same shares and the
/// same bounds of any chance over the picks. And its work grows with the branches, not with the pairs of ways: none of it is counted by the work cap.
/// </summary>
public class EqualPicksParityTests
{
    /// <summary>A branch ending at <paramref name="hp"/> HP.</summary>
    private static SimState Branch(int hp, double weight, IReadOnlyList<SimChoice> choices)
    {
        var state = new SimState { Enemies = { new SimEnemy { Id = 1, Name = "E1", Hp = 50 } }, Weight = weight, Choices = choices.ToArray() };
        state.You.Hp = hp;
        return state;
    }

    /// <summary>
    /// The branches of a random tree: at each node the branch ends at one of a few HPs, rolls (its branches share the picks made so far), or comes to a pick
    /// of two to four options, each option its own point's.
    /// </summary>
    private static void Grow(Random random, List<SimState> branches, double weight, List<SimChoice> choices, int depth, ref long point)
    {
        var kind = depth == 0 ? 0 : random.Next(10);
        if (kind < 3)
        {
            branches.Add(Branch(hp: 10 + random.Next(3), weight, choices));
            return;
        }
        if (kind < 5)
        {
            for (var roll = 0; roll < 2; roll++) Grow(random, branches, weight / 2, choices, depth - 1, ref point);
            return;
        }
        var options = 2 + random.Next(3);
        var at = ++point;
        for (var option = 0; option < options; option++)
            Grow(random, branches, weight / options, [..choices, new SimChoice(at, option, options)], depth - 1, ref point);
    }

    private static List<SimState> Tree(int seed)
    {
        var branches = new List<SimState>();
        long point = 0;
        Grow(new Random(seed), branches, weight: 1, new List<SimChoice>(), depth: 5, ref point);
        // As a step leaves them: branches of the same state and picks are one.
        var merged = new Dictionary<long, SimState>();
        foreach (var branch in branches)
            if (merged.TryGetValue(branch.Key(), out var same)) same.Weight += branch.Weight;
            else merged[branch.Key()] = branch;
        return merged.Values.ToList();
    }

    [Fact]
    public void OneWalkLeavesOutWhatComparingEveryWayDoes()
    {
        var leftOut = 0;
        for (var seed = 0; seed < 3000; seed++)
        {
            var before = Tree(seed);
            var walked = SimEngine.MergeEqualPicks(Tree(seed));
            var compared = Compared(Tree(seed));
            leftOut += before.Count - walked.Count;
            Assert.True(compared.Count == walked.Count, $"seed {seed}: {compared.Count} branches comparing every way, {walked.Count} in one walk");
            Assert.Equal(1, walked.Sum(branch => branch.Weight), precision: 9);
            // The same states with the same shares of their ways, whichever of two ways alike stands for both.
            static IEnumerable<(int Hp, double Share, int Picks)> Ends(List<SimState> branches) =>
                branches.Select(branch => (branch.You.Hp, Math.Round(SimEngine.ShareOfItsWay(branch), 9), branch.Choices.Count)).Order();
            Assert.Equal(Ends(compared), Ends(walked));
            for (var hp = 10; hp < 13; hp++)
            {
                var chances = new[] { before, compared, walked }.Select(branches => new SimOutcome { Branches = branches }.Chance(branch => branch.You.Hp <= hp)).ToList();
                foreach (var chance in chances)
                {
                    Assert.Equal(chances[0].Low, chance.Low, precision: 9);
                    Assert.Equal(chances[0].High, chance.High, precision: 9);
                }
            }
        }
        Assert.True(leftOut > 3000, $"the trees hardly merge ({leftOut} branches left out)");
    }

    /// <summary>One pick of <paramref name="cards"/>, each followed by a pick of four, two of them ending the same.</summary>
    private static List<SimState> ManyWays(int cards)
    {
        var branches = new List<SimState>();
        for (var card = 0; card < cards; card++)
            for (var then = 0; then < 4; then++)
                branches.Add(Branch(hp: 100 + 3 * card + Math.Min(then, 2), weight: 1.0 / cards / 4, [new SimChoice(Point: 1, card, cards), new SimChoice(Point: 2 + card, then, Options: 4)]));
        return branches;
    }

    [Fact]
    public void ItsWorkGrowsWithTheBranches()
    {
        // Comparing every way with every other made its lists again for each way left out: a hundred times the bytes for ten times the ways.
        static long BytesOf(List<SimState> branches, int left)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            Assert.Equal(left, SimEngine.MergeEqualPicks(branches).Count);
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        BytesOf(ManyWays(cards: 10), left: 30);
        var few = BytesOf(ManyWays(cards: 200), left: 600);
        var many = BytesOf(ManyWays(cards: 2000), left: 6000);
        Assert.True(many < 15 * few, $"{few:N0} bytes for 800 ways, {many:N0} for 8,000");
    }

    // ------------------------------------------------------------------ every way compared with every other

    private static List<SimState> Compared(List<SimState> states)
    {
        var keys = states.Select(state => state.Choices.Count > 0 ? state.KeyApartFromChoices() : 0).ToList();
        while (LeaveOutEqualWay(states, keys)) { }
        var merged = new Dictionary<long, SimState>();
        foreach (var state in states)
            if (merged.TryGetValue(state.Key(), out var same)) same.Weight += state.Weight;
            else merged[state.Key()] = state;
        return merged.Values.ToList();
    }

    /// <summary>
    /// A way of picking : the branches whose picks are one path, and how each ends: its key apart from its picks and its share of the
    /// way's rolls (its weight times each pick's options along the path, so ways reached through picks of different sizes compare alike).
    /// </summary>
    private sealed record PickedWay(IReadOnlyList<SimChoice> Path, List<int> Branches, List<(long Key, double Share)> Ends);

    /// <summary>One way MergeEqualPicks leaves out, if there is one (<paramref name="keys"/>: each branch's key apart from its picks, kept in step).</summary>
    private static bool LeaveOutEqualWay(List<SimState> states, List<long> keys)
    {
        var ways = WholeWays(states, keys);
        for (var left = 0; left < ways.Count; left++)
            for (var other = 0; other < ways.Count; other++)
            {
                if (other == left || !SameEnds(ways[left], ways[other]) || !Parted(states, ways[left].Path, ways[other].Path)) continue;
                LeaveOut(states, keys, ways[left], ways[other]);
                return true;
            }
        return false;
    }

    /// <summary>The ways of picking among the branches that are whole here: no branch picks again after one.</summary>
    private static List<PickedWay> WholeWays(List<SimState> states, List<long> keys)
    {
        var ways = new List<PickedWay>();
        for (var i = 0; i < states.Count; i++)
        {
            var path = states[i].Choices;
            if (path.Count == 0) continue;
            var way = ways.Find(candidate => candidate.Path.Count == path.Count && HasPrefix(candidate.Path, path, path.Count));
            if (way == null) ways.Add(way = new PickedWay(path, new List<int>(), new List<(long Key, double Share)>()));
            way.Branches.Add(i);
            way.Ends.Add((keys[i], SimEngine.ShareOfItsWay(states[i])));
        }
        if (ways.Count < 2) return ways;
        var whole = ways.Where(way => !ways.Exists(longer => longer.Path.Count > way.Path.Count && HasPrefix(longer.Path, way.Path, way.Path.Count))).ToList();
        foreach (var way in whole) way.Ends.Sort((first, second) => first.Key.CompareTo(second.Key));
        return whole;
    }

    /// <summary>Two ways end the same: the same states (apart from their picks), each with the same share of its way's rolls.</summary>
    private static bool SameEnds(PickedWay way, PickedWay other)
    {
        if (way.Ends.Count != other.Ends.Count) return false;
        for (var i = 0; i < way.Ends.Count; i++)
        {
            var (key, share) = way.Ends[i];
            var (otherKey, otherShare) = other.Ends[i];
            if (key != otherKey || Math.Abs(share - otherShare) > 1e-9 * Math.Max(share, otherShare)) return false;
        }
        return true;
    }

    /// <summary>
    /// Two ways part at a pick both made, taking different options of it, and from there to each one's last pick every branch past a pick goes on to
    /// the next (no roll between): whatever the player picks there, the least or the most the picks give is over both .
    /// </summary>
    private static bool Parted(List<SimState> states, IReadOnlyList<SimChoice> path, IReadOnlyList<SimChoice> otherPath)
    {
        var common = 0;
        while (common < path.Count && common < otherPath.Count && path[common] == otherPath[common]) common++;
        if (common >= path.Count || common >= otherPath.Count || otherPath[common].Point != path[common].Point) return false;
        for (var depth = common + 1; depth < path.Count; depth++)
            if (!AllGoOn(states, path, depth)) return false;
        for (var depth = common + 1; depth < otherPath.Count; depth++)
            if (!AllGoOn(states, otherPath, depth)) return false;
        return true;
    }

    /// <summary>Every branch that made the picks of <paramref name="path"/> before <paramref name="depth"/> made its pick at depth next (none ended or rolled first).</summary>
    private static bool AllGoOn(List<SimState> states, IReadOnlyList<SimChoice> path, int depth)
    {
        for (var i = 0; i < states.Count; i++)
        {
            var choices = states[i].Choices;
            if (HasPrefix(choices, path, depth) && (choices.Count <= depth || choices[depth].Point != path[depth].Point)) return false;
        }
        return true;
    }

    private static bool HasPrefix(IReadOnlyList<SimChoice> choices, IReadOnlyList<SimChoice> path, int length)
    {
        if (choices.Count < length) return false;
        for (var i = 0; i < length; i++)
            if (choices[i] != path[i]) return false;
        return true;
    }

    /// <summary>
    /// A way left out of its last pick : its branches' logs merged into <paramref name="kept"/>'s branches of the same state (a log is
    /// held over every branch), and the pick's other options' branches take its share, renumbered among one option fewer; one option left, the pick
    /// isn't recorded on them.
    /// </summary>
    private static void LeaveOut(List<SimState> states, List<long> keys, PickedWay way, PickedWay kept)
    {
        var path = way.Path;
        var at = path.Count - 1;
        var pick = path[at];
        foreach (var index in way.Branches)
            foreach (var other in kept.Branches)
                if (keys[other] == keys[index]) { states[other].MergeResults(states[index]); break; }
        for (var i = way.Branches.Count - 1; i >= 0; i--)
        {
            states.RemoveAt(way.Branches[i]);
            keys.RemoveAt(way.Branches[i]);
        }
        var options = pick.Options - 1;
        foreach (var state in states)
        {
            var choices = state.Choices;
            if (!HasPrefix(choices, path, at) || choices.Count <= at || choices[at].Point != pick.Point) continue;
            state.Weight = state.Weight * pick.Options / options;
            var next = new List<SimChoice>(choices);
            if (options == 1) next.RemoveAt(at);
            else next[at] = new SimChoice(pick.Point, choices[at].Option > pick.Option ? choices[at].Option - 1 : choices[at].Option, options);
            state.Choices = next.ToArray();
        }
    }
}
