using System.Reflection;
using System.Reflection.Emit;
using SpireQoL.Procs.Programs;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// Decision #617: every attack intent whose damage is worked out when asked (a lambda passed to its constructor: SingleAttackIntent's or DeathBlowIntent's
/// Func&lt;decimal&gt;; one built from a number is that number for the fight) is one the projection follows on both branches: a number nothing changes, a
/// property of its own a move sets (decision #337), or a sum with its own power's amount (decision #344). A shape it doesn't follow (a product, another
/// creature's power, a getter with a condition, a property a move sets read inside more) fails here, read from each branch's code, before a later turn
/// shows the damage as it stands now.
/// </summary>
public class AttackDamageShapeTests
{
    public static TheoryData<string> Branches => new() { "beta", "main" };

    /// <summary>Every attack intent's damage lambda on a branch: its monster, the lambda, as each monster class's code builds them.</summary>
    private static List<(Type Monster, MethodBase Lambda)> DamageLambdas(BranchCode code)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var found = new List<(Type, MethodBase)>();
        foreach (var monster in code.Monsters())
        {
            var types = new[] { monster }.Concat(monster.GetNestedTypes(all)).ToList();
            foreach (var method in types.SelectMany(type => type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all))))
            {
                if (method.GetMethodBody() == null) continue;
                var ops = code.Read(method);
                for (var i = 0; i + 2 < ops.Count; i++)
                {
                    // ldftn <lambda>; newobj Func<decimal>::.ctor; newobj <an intent>::.ctor(Func<decimal>)
                    if (ops[i].OpCode != OpCodes.Ldftn || ops[i].Member is not { } pointer) continue;
                    if (ops[i + 1] is not { OpCode: var funcOp, Member: { DeclaringType: "Func`1", TypeArguments: ["Decimal"] } } || funcOp != OpCodes.Newobj) continue;
                    if (ops[i + 2] is not { OpCode: var intentOp, Member: { DeclaringType: var intent } } || intentOp != OpCodes.Newobj || !intent.EndsWith("Intent", StringComparison.Ordinal)) continue;
                    var lambda = types.Where(type => type.Name == pointer.DeclaringType).SelectMany(type => type.GetMethods(all)).SingleOrDefault(candidate => candidate.Name == pointer.Name);
                    Assert.True(lambda != null, $"{monster.Name}: the lambda {pointer.DeclaringType}.{pointer.Name} its {intent} is given isn't found");
                    found.Add((monster, lambda!));
                }
            }
        }
        return found;
    }

    [Theory]
    [MemberData(nameof(Branches))]
    public void EveryAttackIntentsDamageIsAShapeTheProjectionFollows(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return; // no decompile of this branch here (docs/DEVELOPMENT.md "Decompiled game source")
        var code = BranchCode.Of(path);
        var shapes = DamageLambdas(code).Select(entry => (entry.Monster.Name, Shape: SimAdapter.DamageShapeOf(entry.Monster, entry.Lambda, code.Read)))
            .OrderBy(entry => entry.Name, StringComparer.Ordinal).ThenBy(entry => entry.Shape.What, StringComparer.Ordinal).ToList();
        var unfollowed = shapes.Where(entry => entry.Shape.Kind == SimAdapter.DamageShapeKind.Unfollowed).Select(entry => $"{entry.Name}: {entry.Shape.What}").ToList();
        Assert.True(unfollowed.Count == 0, "An attack intent's damage the projection reads as it stands now where a later turn's could differ (SimAdapter.DamageShapeOf):\n" + string.Join("\n", unfollowed));
        // What the scan finds today, the same on both branches: Gas Bomb's Explode a number for the fight, The Forgotten's Dread its own Dexterity added, and
        // Waterfall Giant's Pressure Gun and Explode the properties its moves set.
        Assert.Equal(new[]
        {
            "GasBomb: Fixed",
            "TheForgotten: OwnPower DexterityPower",
            "WaterfallGiant: Field Monster.WaterfallGiant.CurrentPressureGunDamage",
            "WaterfallGiant: Field Monster.WaterfallGiant.SteamEruptionDamage",
        }, shapes.Select(entry => entry.Shape.Kind == SimAdapter.DamageShapeKind.Fixed ? $"{entry.Name}: Fixed" : $"{entry.Name}: {entry.Shape.Kind} {entry.Shape.What}"));
    }

    /// <summary>Damage getters in the shapes a monster's could take, each given to an intent as a lambda on it (() => X), for the scan's own rule.</summary>
    private sealed class Shapes
    {
        private readonly MegaCrit.Sts2.Core.Entities.Creatures.Creature? _creature;
        public Shapes(MegaCrit.Sts2.Core.Entities.Creatures.Creature? creature = null) => _creature = creature;
        // Instance members, as a monster's are (the shapes read are this.Creature, this.Twelve), set only by the constructor.
        private readonly int _twelve = 12;
        public MegaCrit.Sts2.Core.Entities.Creatures.Creature Creature => _creature!;
        private int _pressure;
        private int OwnPower => 13 + Creature.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.DexterityPower>();
        private int Product => 2 * Creature.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.StrengthPower>();
        private int Conditional => Creature.HasPower<MegaCrit.Sts2.Core.Models.Powers.StrengthPower>() ? 10 : 5;
        private int Pressure { get => _pressure; set => _pressure = value; }
        private int PressureAndMore { get => _pressure + 3; set => _pressure = value; }
        private int ReadsPressure => Pressure * 2;
        private int Twelve => _twelve;
        private int FieldAndMore => Twelve + _pressure;
        public Func<decimal>[] Lambdas => new Func<decimal>[]
        {
            () => OwnPower, () => Product, () => Conditional, () => Pressure, () => PressureAndMore, () => ReadsPressure, () => FieldAndMore, () => Twelve,
        };
    }

    [Fact]
    public void AShapeTheProjectionDoesntFollowIsUnfollowed()
    {
        // A sum with its own power is followed, as is a property a move sets that its getter returns alone; a product, a condition on a power, more around such a
        // property, a getter reading one and one reading a field a move can set aren't; a number nothing changes is fixed.
        var kinds = new Shapes().Lambdas.Select(lambda => SimAdapter.DamageShapeOf(typeof(Shapes), lambda.Method, RuntimeCode.Read).Kind).ToList();
        Assert.Equal(new[]
        {
            SimAdapter.DamageShapeKind.OwnPower, SimAdapter.DamageShapeKind.Unfollowed, SimAdapter.DamageShapeKind.Unfollowed, SimAdapter.DamageShapeKind.Field,
            SimAdapter.DamageShapeKind.Unfollowed, SimAdapter.DamageShapeKind.Unfollowed, SimAdapter.DamageShapeKind.Unfollowed, SimAdapter.DamageShapeKind.Fixed,
        }, kinds);
    }
}
