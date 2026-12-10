using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Every place the game's models give a card Retain, found in their code on both branches (decision #709): a call of CardCmd.ApplyKeyword or
/// CardModel.AddKeyword whose keywords hold CardKeyword.Retain (or can't be read), of CardCmd.ApplySingleTurnRetain or CardModel.GiveSingleTurnRetain, and
/// a keyword pass's Add of Retain (TryModifyKeywordsInCombat). The hand's flush as the turn ends keeps a card with Retain, and the simulation counts the
/// cards that may (SimPlayer.MayRetain), a card that joins the hand by what its profile says: each place has to be one the simulation follows, by a
/// rule below (a card's upgrade, an enchantment) or a reviewed entry naming how. A new card, power or relic giving a hand card Retain fails here.
/// </summary>
public class RetainGivenScanTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    /// <summary>The places followed, keyed "Class.Method", each with how, or why it needs nothing (decision #709).</summary>
    private static readonly Dictionary<string, string> Reviewed = new(StringComparer.Ordinal)
    {
        ["Snap.OnPlay"] = "a card of your hand you pick: RetainInHandAction, one more that may keep it (decision #707)",
        ["Expertise.OnPlay"] = "main: each card its draw returned (CardCmd.ApplySingleTurnRetain): RetainInHandAction.Drawn, each card the play drew may keep it",
        ["ChoicesParadox.AfterPlayerTurnStart"] = "the cards of its roll before your pick among them (decision #697): the card picked is made into your hand with no profile, one that may keep Retain (SimEngine.RetainJoins)",
        ["MockCardModel.MockKeyword"] = "the game's own test card, never in a fight",
        ["PhantomBladesPower.TryModifyKeywordsInCombat"] = "beta: its keyword pass's Retain on its owner's Shivs: ReadModel.GivesRetain, every card in its owner's hand as it lands and each joining while it's on may keep it",
        ["PhantomBladesPower.AfterApplied"] = "main: Retain on each of its owner's Shivs as it's applied: ModelSpec.GivesRetain (HookReader), every card in its owner's hand may keep it",
        ["PhantomBladesPower.AfterCardEnteredCombat"] = "main: Retain on a Shiv entering the fight: ModelSpec.GivesRetain (HookReader), each card joining its owner's hand while it's on may keep it",
    };

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryRetainGivenIsFollowed(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here
        var code = BranchCode.Of(path);
        var retain = Convert.ToInt64(code.Assembly.GetTypes().First(type => type.IsEnum && type.Name == "CardKeyword").GetField("Retain")!.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture);
        var found = Places(code, retain).ToList();
        // The rules hold for what they're for: upgrades that add Retain (Dredge, Scrawl), enchantments that do (Steady).
        Assert.Contains(found, place => Rule(place) == "its upgrade");
        Assert.Contains(found, place => Rule(place) == "its card's keywords");
        var unfollowed = found.Where(place => !Reviewed.ContainsKey(place.Key) && Rule(place) == null).Select(place => $"{place.Key} ({place.Call})").Distinct().ToList();
        Assert.True(unfollowed.Count == 0, $"{branch}: Retain given where the simulation doesn't follow it (decision #709):\n" + string.Join("\n", unfollowed));
        // An enchantment adding Retain given in a fight: its OnEnchant counts as acting on its card alone (SimAdapter.EnchantmentActsOnlyOnItsPlay), so a
        // play enchanting a card it makes with one would be followed with the card counted by its class's profile, which keeps none.
        var retaining = found.Where(place => Rule(place) == "its card's keywords").Select(place => place.Class).ToHashSet(StringComparer.Ordinal);
        var enchanting = Calls(code, "CardCmd.Enchant").Where(call => call.Generic.Any(retaining.Contains) && !OutsideFights(call.Class, call.Method)).Select(call => $"{call.Class.Name}.{call.Method} ({string.Join(", ", call.Generic)})").Distinct().ToList();
        Assert.True(enchanting.Count == 0, $"{branch}: an enchantment adding Retain given in a fight:\n" + string.Join("\n", enchanting));
    }

    [Fact]
    public void EveryReviewedPlaceIsStillOne()
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var path in new[] { BranchCode.BetaPath, BranchCode.MainPath })
        {
            if (!File.Exists(path)) return; // a branch's decompile missing: can't tell
            var code = BranchCode.Of(path);
            var retain = Convert.ToInt64(code.Assembly.GetTypes().First(type => type.IsEnum && type.Name == "CardKeyword").GetField("Retain")!.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture);
            found.UnionWith(Places(code, retain).Select(place => place.Key));
        }
        Assert.DoesNotContain(Reviewed.Keys, key => !found.Contains(key));
    }

    /// <summary>A place a rule follows for every class like it, or null.</summary>
    private static string? Rule(Place place) => place switch
    {
        // A card whose upgrade adds Retain (Dredge, Scrawl...): SimAdapter.RetainsOnceUpgraded reads its upgraded copy's keywords, and an upgrade of
        // the hand or the piles the simulation follows gives it Retain (SimPlayer.RetainIfUpgraded, SimDrawCard.RetainsUpgraded).
        { Kind: "card", Method: "OnUpgrade" } => "its upgrade",
        // An enchantment's Retain (Steady, Royally Approved) is on its card's keywords, read as the card's profile is made (CardModel.ShouldRetainThisTurn),
        // as long as no fight gives one (held below).
        { Kind: "enchantment", Method: "OnEnchant" } => "its card's keywords",
        _ => null,
    };

    /// <summary>
    /// Code that runs outside fights only: an event's, an Ancient's, a relic's AfterObtained (Royal Stamp's Royally Approved on a card of your deck): their
    /// enchantments go on your deck's cards, which the next fight reads.
    /// </summary>
    private static bool OutsideFights(Type type, string method) =>
        type.Namespace is "MegaCrit.Sts2.Core.Models.Events" or "MegaCrit.Sts2.Core.Models.Ancients" || method == "AfterObtained";

    /// <summary>Every call of <paramref name="name"/> in the models' code, by its outer class and method, with the generic arguments it's called with.</summary>
    private static IEnumerable<(Type Class, string Method, IReadOnlyList<string> Generic)> Calls(BranchCode code, string name)
    {
        foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true))
        {
            var outer = type;
            while (outer.DeclaringType != null) outer = outer.DeclaringType;
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
                foreach (var instruction in code.Read(method))
                    if (instruction.IsCall && instruction.Member is { } member && member.FullName == name) yield return (outer, MethodName(type, method), member.GenericArguments);
        }
    }

    private sealed record Place(string Class, string Kind, string Method, string Call)
    {
        public string Key => Class + "." + Method;
    }

    /// <summary>Every call in the models' code that gives a card Retain, by its outer class and method (an async method's by its state machine's name).</summary>
    private static IEnumerable<Place> Places(BranchCode code, long retain)
    {
        foreach (var type in code.Assembly.GetTypes().Where(type => type.Namespace?.StartsWith("MegaCrit.Sts2.Core.Models", StringComparison.Ordinal) == true))
        {
            var outer = type;
            while (outer.DeclaringType != null) outer = outer.DeclaringType;
            var kind = GameTypes.Derives(outer, "CardModel") ? "card" : GameTypes.Derives(outer, "EnchantmentModel") ? "enchantment" : "model";
            foreach (var method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                var ops = code.Read(method);
                for (var i = 0; i < ops.Count; i++)
                {
                    if (!ops[i].IsCall || ops[i].Member is not { } member) continue;
                    var name = MethodName(type, method);
                    var gives = member.FullName switch
                    {
                        "CardCmd.ApplySingleTurnRetain" or "CardModel.GiveSingleTurnRetain" => true,
                        "CardCmd.ApplyKeyword" or "CardModel.AddKeyword" => Keywords(ops, i) is not { } keywords || keywords.Contains(retain),
                        _ => member.Name == "Add" && name == "TryModifyKeywordsInCombat" && (Keywords(ops, i) is not { } added || added.Contains(retain)),
                    };
                    if (gives && outer.Name != "CardModel") yield return new Place(outer.Name, kind, name, member.FullName);
                }
            }
        }
    }

    /// <summary>The method a body is: its own name, or an async method's (its state machine "&lt;Method&gt;d__N", nested in the class).</summary>
    private static string MethodName(Type type, MethodBase method) =>
        type.DeclaringType != null && type.Name.StartsWith('<') && type.Name.IndexOf('>') is > 1 and var end ? type.Name[1..end] : method.Name;

    /// <summary>
    /// The keywords a call at <paramref name="call"/> is given: a constant just before it, or a params array's constants stored into it after its newarr.
    /// Null when they aren't constants there (a keyword from a local or a field: can't be told).
    /// </summary>
    private static List<long>? Keywords(List<CodeOp> ops, int call)
    {
        if (call == 0) return null;
        if (ops[call - 1].Integer is { } single) return new List<long> { single };
        var keywords = new List<long>();
        for (var j = call - 1; j >= 0; j--)
        {
            var instruction = ops[j];
            if (instruction.OpCode == OpCodes.Newarr) return keywords;
            if (instruction.OpCode == OpCodes.Stelem_I4 && j > 0 && ops[j - 1].Integer is { } stored) keywords.Add(stored);
            else if (instruction.OpCode != OpCodes.Stelem_I4 && instruction.OpCode != OpCodes.Dup && instruction.Integer == null) return null;
        }
        return null;
    }
}
