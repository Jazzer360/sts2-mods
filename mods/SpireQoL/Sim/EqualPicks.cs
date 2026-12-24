namespace SpireQoL.Sim;

/// <summary>
/// The ways of picking SimEngine.MergeEqualPicks leaves out (decision #443, its rule there), found in one walk over the branches (decision #902): the picks
/// the branches made are a tree (a node for each path of picks, a pick below it for each point one was made at, a node for each option taken), and a way
/// of picking that's whole is a node every branch there ends at.
/// <para>
/// Two whole ways part at a pick both made with no roll between it and either one's last where, going up from each, every node on the way has all of its
/// branches making the same next pick, up to the pick they part at. So each way goes up as far as that holds, and two may stand for one another exactly
/// where that ends at the same pick: the ways are gathered by it and by how they end, in the branches' order, and each is left out for the next of its
/// kind. Comparing every way with every other, again after each one left out, took nine tenths of the time of a play that auto-plays cards with a pick
/// (Lost Lute playing Wah Ki off the draw pile: thousands of ways, minutes at the caps), none of which the work cap counts.
/// </para>
/// </summary>
internal static class EqualPicks
{
    /// <summary>A path of picks: the pick it took its last option of (-1: the root, no pick made), that option, and the path before it.</summary>
    private readonly record struct Node(int Before, int Pick, int Option);

    /// <summary>A pick made at the end of a path: its point's options, as many as are left, and the options left out.</summary>
    private sealed class Pick(SimChoice choice)
    {
        public readonly int Options = choice.Options;
        public int Left = choice.Options;
        public List<int>? LeftOut;

        public int Renumbered(int option)
        {
            var before = 0;
            if (LeftOut != null)
                foreach (var gone in LeftOut)
                    if (gone < option) before++;
            return option - before;
        }
    }

    /// <summary>A whole way's branch: the way, the branch's key apart from its picks, and its index.</summary>
    private readonly record struct End(int Way, long Key, int Branch);

    /// <summary>
    /// Leaves out every way of picking that ends as another it may stand for, from <paramref name="states"/> and <paramref name="keys"/> (each branch's key
    /// apart from its picks) alike; false where none does. A pick left with one option is recorded no more, so other ways may be alike then: asked again
    /// until it's false.
    /// </summary>
    public static bool LeaveOut(List<SimState> states, List<long> keys)
    {
        var nodes = new List<Node> { new(Before: -1, Pick: -1, Option: 0) };
        var picks = new List<Pick>();
        // Of each node: a branch ends there; the pick its branches go on to (-1: none), or -2 for more than one.
        var ends = new List<bool> { false };
        var goesOn = new List<int> { -1 };
        var children = new Dictionary<(int Node, SimChoice Choice), int>();
        var picksAt = new Dictionary<(int Node, long Point), int>();
        var at = new int[states.Count];
        for (var i = 0; i < states.Count; i++)
        {
            var node = 0;
            foreach (var choice in states[i].Choices)
            {
                if (!children.TryGetValue((node, choice), out var child))
                {
                    if (!picksAt.TryGetValue((node, choice.Point), out var pick))
                    {
                        picksAt[(node, choice.Point)] = pick = picks.Count;
                        picks.Add(new Pick(choice));
                        goesOn[node] = goesOn[node] == -1 ? pick : -2;
                    }
                    children[(node, choice)] = child = nodes.Count;
                    nodes.Add(new Node(node, pick, choice.Option));
                    ends.Add(false);
                    goesOn.Add(-1);
                }
                node = child;
            }
            ends[node] = true;
            at[i] = node;
        }

        // The whole ways, in the order of their first branches, each with its branches in the order of their keys.
        var wayOf = new int[nodes.Count];
        Array.Fill(wayOf, -1);
        var ways = new List<int>();
        var ended = new List<End>(states.Count);
        for (var i = 0; i < states.Count; i++)
        {
            var node = at[i];
            if (node == 0 || goesOn[node] != -1) continue;
            if (wayOf[node] < 0)
            {
                wayOf[node] = ways.Count;
                ways.Add(node);
            }
            ended.Add(new End(wayOf[node], keys[i], i));
        }
        if (ways.Count < 2) return false;
        ended.Sort((first, second) => first.Way != second.Way ? first.Way.CompareTo(second.Way)
            : first.Key != second.Key ? first.Key.CompareTo(second.Key) : first.Branch.CompareTo(second.Branch));
        var from = new int[ways.Count + 1];
        for (var i = 0; i < ended.Count; i++) from[ended[i].Way + 1] = i + 1;

        // Each way's next of its kind: it ends in as many states of the same keys, and goes up to the same pick.
        var nextAlike = new int[ways.Count];
        var kinds = new Dictionary<(int Pick, int Keys), int>();
        for (var way = ways.Count - 1; way >= 0; way--)
        {
            var hash = new HashCode();
            for (var i = from[way]; i < from[way + 1]; i++) hash.Add(ended[i].Key);
            var pick = nodes[ways[way]].Pick;
            for (var node = nodes[ways[way]].Before; node != 0 && !ends[node] && goesOn[node] >= 0; node = nodes[node].Before) pick = nodes[node].Pick;
            var kind = (pick, hash.ToHashCode());
            nextAlike[way] = kinds.TryGetValue(kind, out var next) ? next : -1;
            kinds[kind] = way;
        }

        bool[]? leftOut = null;
        for (var way = 0; way < ways.Count; way++)
            for (var other = nextAlike[way]; other >= 0; other = nextAlike[other])
            {
                if (!SameEnds(states, ended, (from[way], from[way + 1]), (from[other], from[other + 1]))) continue;
                (leftOut ??= new bool[nodes.Count])[ways[way]] = true;
                // Its logs go into the other's branches of the same state: a log is held over every branch.
                for (var i = 0; i < from[way + 1] - from[way]; i++) states[ended[from[other] + i].Branch].MergeResults(states[ended[from[way] + i].Branch]);
                // Its last pick with an option still beside its own has one fewer (one a way left out before it left alone is no pick any more).
                var last = ways[way];
                while (picks[nodes[last].Pick].Left == 1) last = nodes[last].Before;
                var pick = picks[nodes[last].Pick];
                pick.Left--;
                (pick.LeftOut ??= new()).Add(nodes[last].Option);
                break;
            }
        if (leftOut == null) return false;

        var kept = 0;
        for (var i = 0; i < states.Count; i++)
        {
            if (leftOut[at[i]]) continue;
            TakeShares(states[i], at[i], nodes, picks);
            states[kept] = states[i];
            keys[kept++] = keys[i];
        }
        states.RemoveRange(kept, states.Count - kept);
        keys.RemoveRange(kept, keys.Count - kept);
        return true;
    }

    /// <summary>
    /// A branch kept takes its share of what's left of each pick it made (each option still holds an equal share of the pick's weight), its option renumbered
    /// among those left; a pick with one option left isn't recorded.
    /// </summary>
    private static void TakeShares(SimState state, int at, List<Node> nodes, List<Pick> picks)
    {
        var (changed, recorded) = (false, 0);
        for (var node = at; node != 0; node = nodes[node].Before)
        {
            var pick = picks[nodes[node].Pick];
            if (pick.LeftOut != null) changed = true;
            if (pick.LeftOut == null || pick.Left > 1) recorded++;
        }
        if (!changed) return;
        var choices = state.Choices;
        var left = new SimChoice[recorded];
        var depth = choices.Count;
        for (var node = at; node != 0; node = nodes[node].Before)
        {
            depth--;
            var pick = picks[nodes[node].Pick];
            if (pick.LeftOut == null)
            {
                left[--recorded] = choices[depth];
                continue;
            }
            state.Weight = state.Weight * pick.Options / pick.Left;
            if (pick.Left > 1) left[--recorded] = new SimChoice(choices[depth].Point, pick.Renumbered(choices[depth].Option), pick.Left);
        }
        state.Choices = left;
    }

    /// <summary>Two ways end the same: the same states (apart from their picks), each with the same share of its way's rolls.</summary>
    private static bool SameEnds(List<SimState> states, List<End> ended, (int From, int To) way, (int From, int To) other)
    {
        if (way.To - way.From != other.To - other.From) return false;
        for (var i = 0; i < way.To - way.From; i++)
        {
            var (end, otherEnd) = (ended[way.From + i], ended[other.From + i]);
            if (end.Key != otherEnd.Key) return false;
            var (share, otherShare) = (SimEngine.ShareOfItsWay(states[end.Branch]), SimEngine.ShareOfItsWay(states[otherEnd.Branch]));
            if (Math.Abs(share - otherShare) > 1e-9 * Math.Max(share, otherShare)) return false;
        }
        return true;
    }
}
