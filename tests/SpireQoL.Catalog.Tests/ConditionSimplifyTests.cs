using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// A condition's terms are simplified with bit sets (decision #795): the same terms, in the same order, as the rules applied to the tests' lists one by
/// one (the reference here, the reader's before), for conditions made by or and and over a few branches, as the reader's are.
/// </summary>
public class ConditionSimplifyTests
{
    private static ConditionLiteral Literal(int branch, bool holds) => new($"Model.Method:{branch:X4}", new ConstantValue(branch), holds);

    /// <summary>A condition of a few ways, each testing some of <paramref name="branches"/> branches one way or the other.</summary>
    private static ProgramCondition RandomCondition(Random random, int branches)
    {
        var condition = ProgramCondition.Never;
        var ways = random.Next(1, 7);
        for (var way = 0; way < ways; way++)
        {
            var term = ProgramCondition.Always;
            var tests = random.Next(0, 5);
            for (var test = 0; test < tests; test++) term = term.And(Literal(random.Next(branches), random.Next(2) == 0));
            condition = condition.Or(term);
        }
        return condition;
    }

    private static List<List<(string At, bool Holds)>> TermsOf(ProgramCondition condition) =>
        condition.Terms.Select(term => term.Select(literal => (literal.At, literal.Holds)).ToList()).ToList();

    /// <summary>The rules on the tests' lists, pair by pair from the start again after each change: the reader's simplification before decision #795.</summary>
    private static List<List<(string At, bool Holds)>> Reference(IEnumerable<List<(string At, bool Holds)>> terms)
    {
        var sets = terms.Select(term => term.Distinct().ToList()).ToList();
        sets.RemoveAll(term => term.Any(literal => term.Contains((literal.At, !literal.Holds))));
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var i = 0; i < sets.Count && !changed; i++)
                for (var j = 0; j < sets.Count && !changed; j++)
                {
                    if (i == j) continue;
                    var first = sets[i];
                    var second = sets[j];
                    if (first.All(second.Contains) && (first.Count < second.Count || i < j))
                    {
                        sets.RemoveAt(j);
                        changed = true;
                        continue;
                    }
                    foreach (var literal in first)
                    {
                        var negated = (literal.At, !literal.Holds);
                        if (!second.Contains(negated) || !first.Where(other => other != literal).All(second.Contains)) continue;
                        sets[j] = second.Where(other => other != negated).ToList();
                        changed = true;
                        break;
                    }
                }
        }
        return sets.Select(term => term.OrderBy(literal => literal.At, StringComparer.Ordinal).ToList()).ToList();
    }

    private static void AssertSame(List<List<(string At, bool Holds)>> expected, ProgramCondition actual, string what)
    {
        var made = TermsOf(actual);
        Assert.True(expected.Count == made.Count && expected.Zip(made).All(pair => pair.First.SequenceEqual(pair.Second)),
            $"{what}: expected {string.Join(" or ", expected.Select(term => string.Join(" and ", term)))}, was {actual}");
    }

    [Fact]
    public void OrAndAndSimplifyAsTheRulesOnTheTestsListsDo()
    {
        var random = new Random(795);
        for (var round = 0; round < 3000; round++)
        {
            // Up to 40 branches: past one word of bits (two bits a branch) too.
            var branches = round % 3 == 0 ? random.Next(28, 41) : random.Next(2, 9);
            var left = RandomCondition(random, branches);
            var right = RandomCondition(random, branches);
            AssertSame(Reference(TermsOf(left).Concat(TermsOf(right))), left.Or(right), $"round {round}: {left} or {right}");
            if (left.IsAlways || right.IsAlways) continue;
            var crossed = TermsOf(left).SelectMany(those => TermsOf(right).Select(these => those.Concat(these).Distinct().ToList()));
            AssertSame(Reference(crossed), left.And(right), $"round {round}: ({left}) and ({right})");
        }
    }
}
