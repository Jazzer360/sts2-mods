using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Powers;

namespace SpireQoL.Catalog.Tests;

/// <summary>A board a card is played on by the game and by the simulator, built the same way each time.</summary>
internal sealed record PlayBoard(string Name, Action<HeadlessFight> SetUp, int EnemyHp = 100)
{
    /// <summary>The character whose card pool holds <paramref name="card"/> (its random cards come from it), else the Ironclad.</summary>
    public static CharacterModel CharacterOf(CardModel card) =>
        ModelDb.AllCharacters.FirstOrDefault(character => character.CardPool.AllCards.Any(pooled => pooled.GetType() == card.GetType())) ?? ModelDb.Character<Ironclad>();

    /// <param name="first">The first enemy; an Axebot where it doesn't matter which.</param>
    public HeadlessFight Fight(CardModel card, string seed, MonsterModel? first = null)
    {
        var fight = new HeadlessFight(CharacterOf(card), seed, new (MonsterModel, int?)[] { (first ?? ModelDb.Monster<Axebot>(), EnemyHp), (ModelDb.Monster<Nibbit>(), EnemyHp) });
        fight.Me.Creature.SetMaxHpInternal(80);
        fight.Me.Creature.SetCurrentHpInternal(60);
        fight.Me.PlayerCombatState!.Energy = 5;
        fight.Me.PlayerCombatState.Stars = 6;
        SetUp(fight);
        return fight;
    }

    private static void Piles(HeadlessFight fight, int draw, int discard)
    {
        fight.Add<StrikeIronclad>();
        fight.Add<DefendIronclad>();
        fight.Add<Bash>(upgraded: true);
        fight.Add<Burn>();
        CardModel[] cycle = { ModelDb.Card<StrikeIronclad>(), ModelDb.Card<DefendIronclad>(), ModelDb.Card<Inflame>(), ModelDb.Card<Dazed>(), ModelDb.Card<ShrugItOff>(), ModelDb.Card<Zap>() };
        for (var i = 0; i < draw; i++) fight.Add(cycle[i % cycle.Length], PileType.Draw);
        for (var i = 0; i < discard; i++) fight.Add(cycle[(i + 2) % cycle.Length], PileType.Discard, upgraded: i % 2 == 0 && cycle[(i + 2) % cycle.Length].IsUpgradable);
        fight.Add<DefendIronclad>(PileType.Exhaust);
    }

    public static readonly PlayBoard[] All =
    {
        new("full piles", fight => Piles(fight, draw: 8, discard: 4)),
        new("thin draw pile", fight => { Piles(fight, draw: 1, discard: 5); foreach (var enemy in fight.Combat.Enemies) enemy.GainBlockInternal(7); }),
        new("almost dead", fight => Piles(fight, draw: 5, discard: 2), EnemyHp: 5),
        new("nothing else", _ => { }),
        new("no draw pile", fight =>
        {
            fight.Add<StrikeSilent>(upgraded: true);
            fight.Add<Discovery>();
            fight.Add<Slimed>();
            fight.Me.Creature.GainBlockInternal(9);
            fight.Apply(ModelDb.Power<PoisonPower>(), fight.Combat.Enemies[0], 5);
            fight.Apply(ModelDb.Power<WeakPower>(), fight.Combat.Enemies[0], 1);
            fight.Combat.Enemies[0].GainBlockInternal(4);
        }),
        new("full hand", fight =>
        {
            Piles(fight, draw: 7, discard: 1);
            for (var i = 0; i < 5; i++) fight.Add(i % 2 == 0 ? ModelDb.Card<Shiv>() : ModelDb.Card<Discovery>());
            fight.Apply(ModelDb.Power<WeakPower>(), fight.Me.Creature, 1);
            fight.Apply(ModelDb.Power<FrailPower>(), fight.Me.Creature, 1);
        }),
        new("powers", fight =>
        {
            Piles(fight, draw: 6, discard: 3);
            fight.Apply(ModelDb.Power<StrengthPower>(), fight.Me.Creature, 2);
            fight.Apply(ModelDb.Power<DexterityPower>(), fight.Me.Creature, 1);
            fight.Apply(ModelDb.Power<ArtifactPower>(), fight.Combat.Enemies[0], 1);
            fight.Apply(ModelDb.Power<VulnerablePower>(), fight.Combat.Enemies[1], 2);
            fight.Apply(ModelDb.Power<ThornsPower>(), fight.Combat.Enemies[1], 2);
        }),
        new("no energy", fight =>
        {
            Piles(fight, draw: 4, discard: 3);
            fight.Me.PlayerCombatState!.Energy = 0;
            fight.Apply(ModelDb.Power<VigorPower>(), fight.Me.Creature, 3);
            fight.Apply(ModelDb.Power<ThornsPower>(), fight.Combat.Enemies[0], 3);
            fight.Apply(ModelDb.Power<BufferPower>(), fight.Combat.Enemies[1], 1);
        }),
        new("orbs and Osty", fight =>
        {
            Piles(fight, draw: 5, discard: 3);
            var choices = new BlockingPlayerChoiceContext();
            HeadlessFight.Finished(OrbCmd.AddSlots(fight.Me, 3));
            HeadlessFight.Finished(OrbCmd.Channel<LightningOrb>(choices, fight.Me));
            HeadlessFight.Finished(OrbCmd.Channel<FrostOrb>(choices, fight.Me));
            HeadlessFight.Finished(OrbCmd.Channel<DarkOrb>(choices, fight.Me));
            HeadlessFight.Finished(OstyCmd.Summon(choices, fight.Me, 6, source: null));
            fight.Apply(ModelDb.Power<DoomPower>(), fight.Combat.Enemies[0], 9);
        }),
    };
}
