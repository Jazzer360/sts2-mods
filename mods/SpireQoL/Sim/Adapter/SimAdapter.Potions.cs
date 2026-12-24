using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using SpireQoL.Procs.Programs;
using static SpireQoL.Procs.Programs.StepValues;
using Sts2Mods.Core.Game;

namespace SpireQoL.Sim;

/// <summary>
/// A potion's use built from its code (decisions #313, #335): its OnUse read as a play (PotionPrograms.AsPlay: the creature it's used on is the
/// play's target) and translated by the card translation (SimAdapter.Steps), the one translator of what you play or use: each command step into the
/// simulator's action for that command, in its code's order, its amounts the potion's own values. What only a card has (its cost, its replays, its
/// own place in your piles) is absent. A command, a whom, an amount or a condition it can't follow makes the use unknown where it runs (a
/// NotModelledAction with why: `?` and a range), never left out. The use's own frame is the simulator's (SimEngine.RunPotionUse: it leaves the belt,
/// then BeforePotionUsed, its body, the log, AfterPotionUsed). The commands a potion's code calls are held to the card translation's lists, on both
/// branches, by the potion scan (PotionScanTests).
/// </summary>
public static partial class SimAdapter
{
    /// <summary>
    /// The potions you can drink or throw in a fight (decision #313): CombatOnly and AnyTime, not one that acts on its own (Automatic: Fairy in a
    /// Bottle, whose revive the simulator already follows).
    /// </summary>
    public static bool Usable(PotionModel potion) => potion.Usage is MegaCrit.Sts2.Core.Entities.Potions.PotionUsage.CombatOnly or MegaCrit.Sts2.Core.Entities.Potions.PotionUsage.AnyTime;

    /// <summary>
    /// The use of <paramref name="potion"/> aimed at <paramref name="targetId"/> (an enemy's id, Who.You, a teammate it's thrown at, Who.None for
    /// none), as a SimPlay with its Potion set: its body from its code through the card translation, the listeners of its hooks the simulator can't
    /// follow made unknown.
    /// </summary>
    public static SimPlay Potion(PotionModel potion, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids, int targetId)
    {
        using var reads = Sts2State.TrackReads();
        var name = potion.GetType().Name;
        var play = new SimPlay
        {
            Name = name, TargetId = targetId, HandDelta = 0,
            Potion = new SimPotionUse(name, Who.You, targetId, Fairy: CountsAsFairy(potion)),
        };
        // Whom it's used on: an enemy (the play's aimed enemy), or a player (you, or the teammate it's thrown at: the play's player target).
        var target = CreatureOf(targetId, me, combat, ids);
        var enemy = target != null && ids.ContainsKey(target) ? target : null;
        var player = target != null && Who.IsPlayer(targetId) ? targetId : Who.None;
        var steps = StepPlayOf(potion, me, combat, ids, play, enemy, owner: Who.You, ally: player == Who.None ? null : target, allyId: player, plays: 1, boardTarget: target);
        if (steps.Program.Steps.Count == 0 && PotionRuns(potion))
            play.Body.Add(new NotModelledAction($"{name}'s OnUse isn't read"));
        else play.Body = BodyFromSteps(steps);
        // A listener whose class answers a potion hook the simulator doesn't run for it: what it does is unknown (a read model, or a hand-written one, runs).
        foreach (var hook in new[] { nameof(AbstractModel.BeforePotionUsed), nameof(AbstractModel.AfterPotionUsed) })
            if (UnfollowedListener(me, combat, hook) is { } listener) play.Body.Insert(0, new NotModelledAction($"{listener}'s {hook} isn't followed"));
        if (reads.Unread.Count > 0) play.Body.Insert(0, new UnreadAction(reads.Unread[0]));
        return play;
    }

    /// <summary>
    /// The use auto-plays the top of your draw pile (CardPileCmd.AutoPlayFromDrawPile in its code: Distilled Chaos) when used on you: what it plays
    /// needs each pile card's play from there, which the forecast's board doesn't build (Build's pileAutoPlays: its own start, decision #338).
    /// </summary>
    public static bool PlaysFromDrawPile(PotionModel potion, int aim) => aim == Who.You && CardEffects.AutoPlaysFromDrawPile(potion.GetType());

    /// <summary>
    /// The potion's code gives cards to a hand (decision #584): a make into a hand (MadeCards: CardPileCmd.AddGeneratedCardToCombat, AddGeneratedCardsToCombat,
    /// a helper such as Soul.CreateInHand), or a move into it from a pile (CardEffects.TakesIntoHandOf: CardPileCmd.Add to the hand, Liquid Memories' and Droplet
    /// of Precognition's pick). Read once per class from its code, never a list: the potions whose use a full hand can turn cards away from, and so the ones
    /// whose use Potion Tags searches with no relic listening (its crossed tag, PotionTabs.HandFull).
    /// </summary>
    public static bool GivesCardsToAHand(PotionModel potion) => GivesToAHand.GetOrAdd(potion.GetType(), type =>
        MadeCards.Of(type).Any(make => make.By != MadeCards.Way.AfterPlay && MadeCards.IntoHand(make)) || CardEffects.TakesIntoHandOf(type).Count > 0);

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, bool> GivesToAHand = new();

    /// <summary>The potion's class overrides OnUse (a potion with none, the game's deprecated one, does nothing).</summary>
    private static bool PotionRuns(PotionModel potion) =>
        potion.GetType().GetMethod(ReflectedMembers.OnUse.Name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public) is { } onUse
        && onUse.DeclaringType != typeof(PotionModel);

    /// <summary>
    /// The aim a creature is (an enemy's id, you, a teammate; Who.None for none or one the simulator doesn't name): a potion's target as the simulator keys it.
    /// Asked every frame while a potion is aimed or its Drink selected (Play Preview): it makes nothing (a dev review: a lambda capturing the target made its
    /// closure on every call, 24 bytes a frame for each feature showing the preview).
    /// </summary>
    public static int AimOf(Creature? target, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        if (target == null) return Who.None;
        if (ReferenceEquals(target, me.Creature)) return Who.You;
        if (ids.TryGetValue(target, out var enemyId)) return enemyId;
        return TeammateIndex(target, me, combat) is var index and >= 0 ? Who.Teammate(index) : Who.None;
    }

    /// <summary>The creature an aim names (an enemy by its id, you, a teammate), or null.</summary>
    private static Creature? CreatureOf(int id, Player me, ICombatState combat, IReadOnlyDictionary<Creature, int> ids)
    {
        if (id == Who.You) return me.Creature;
        if (Who.TeammateIndex(id) is var teammateIndex and >= 0)
            return Teammates(me, combat) is var mates && teammateIndex < mates.Count ? mates[teammateIndex].Creature : null;
        return ids.FirstOrDefault(entry => entry.Value == id).Key;
    }

    /// <summary>
    /// The step acts on the cards of the teammate the play is aimed at: a card command of a potion thrown at them (their hand, their piles, a card made or
    /// forged for them; their draws are followed as a card's draws for a teammate are, TeammateDraws), or a card's take of one they pick (Tutor's).
    /// </summary>
    private static bool ActsOnTheirCards(CommandStep command, StepPlay play) =>
        Who.TeammateIndex(play.AllyId) >= 0 && (play.Card != null
            ? command.Command is { DeclaringType: "CardPileCmd", Name: "Add" } && PickerOf(ValueAt(command, 0), play) != null
            : command.Command.DeclaringType is "CardCmd" or "ForgeCmd"
              || command.Command.DeclaringType == "CardPileCmd" && command.Command.Name is not ("Draw" or "DrawWithoutBlockingOnOtherPlayers"));

    /// <summary>
    /// The step on the cards of the teammate it's aimed at (ActsOnTheirCards, decision #920): what it does to their hand's size and their piles' counts, which
    /// everyone sees, the same whichever cards those are (TheirCardsAction), or a card made for them. Unknown where what it does is up to which cards they
    /// are: their draw pile auto-played (Distilled Chaos), a discard of theirs that could be a Sly card (it plays itself), a command none of these cases reads.
    /// </summary>
    private static (List<SimAction> Actions, ProgramCondition? Guard) TheirCardsFrom(CardEffects.Found found, StepPlay play)
    {
        var command = found.Command;
        var player = play.AllyId;
        (List<SimAction>, ProgramCondition?) Does(TheirCards change, int count = 1) =>
            (new List<SimAction> { new TheirCardsAction(player, change) { Count = count } }, ProgramCondition.Always);
        var unknown = (Unknown(play, $"{command.Command.FullName} on a teammate's cards: not followed"), (ProgramCondition?)null);
        var piles = play.Ally?.Player?.PlayerCombatState;
        switch (command.Command.DeclaringType, command.Command.Name)
        {
            case ("CardPileCmd", "Add"):
            {
                if (CardEffects.TakesIntoHandOf(play.Program, potion: true).FirstOrDefault(take => ReferenceEquals(take.Command, command)) is { } intoHand)
                    return intoHand switch
                    {
                        { Way: CardEffects.TakeWay.Picked, ChoosesHowMany: false, PickPile: PileType.Draw } => Does(TheirCards.DrawPileIntoHand, Number(play, intoHand.PerPick, fallback: 1)),
                        { Way: CardEffects.TakeWay.Picked, ChoosesHowMany: false, PickPile: PileType.Discard } => Does(TheirCards.DiscardPileIntoHand, Number(play, intoHand.PerPick, fallback: 1)),
                        _ => unknown,
                    };
                var drawPile = ((int)PileType.Draw).ToString(System.Globalization.CultureInfo.InvariantCulture);
                return Argument(command, 1) == drawPile && MovesYourWholeHand(command, play) ? Does(TheirCards.HandIntoDrawPile) : unknown;
            }
            case ("CardPileCmd", "Shuffle") when found.Condition.IsAlways:
                return Does(TheirCards.DiscardPileIntoDrawPile);
            case ("CardPileCmd", "AutoPlayFromDrawPile"):
                // With no card to play there, nothing.
                return piles is { DrawPile.Cards.Count: 0, DiscardPile.Cards.Count: 0 } ? (new List<SimAction>(), null) : unknown;
            case ("CardCmd", "Exhaust"):
                return CardEffects.ExhaustsOfOthers(play.Type).FirstOrDefault(take => ReferenceEquals(take.Command, command)) switch
                {
                    { Way: CardEffects.TakeWay.Each, ItemTest.IsAlways: true } each when CardEffects.IsYourWholeHand(each.Items) => Does(TheirCards.HandExhausted),
                    { Way: CardEffects.TakeWay.Picked, ItemTest.IsAlways: true, ChoosesHowMany: true, PickPile: null or PileType.Hand } => Does(TheirCards.ChosenExhausted),
                    _ => unknown,
                };
            case ("CardCmd", "DiscardAndDraw"):
                return CardEffects.Discards(play.Type).FirstOrDefault(take => ReferenceEquals(take.Command, command)) is
                           { Way: CardEffects.TakeWay.Picked, ItemTest.IsAlways: true, ChoosesHowMany: true, PickPile: null or PileType.Hand }
                       && piles != null && !piles.AllCards.Any(BoardReads.Sly)
                    ? Does(TheirCards.ChosenDiscardedThenDrawn) : unknown;
            case ("CardCmd", "Upgrade"):
                return UpgradeTargetOf(command, play.Program) switch
                {
                    { Target: UpgradeTarget.Piles, Piles: UpgradedPiles.Hand } when !UpgradesRandomCards(command, play.Program) =>
                        (new List<SimAction> { new UpgradeCardsAction(UpgradedPiles.Hand, play.Name) { Player = player, Unseen = play.Ally?.Player is { } ally ? UnseenUpgraded(ally, play.Combat, play.Ids, player) : null } }, ProgramCondition.Always),
                    { Target: UpgradeTarget.MadeCard } => (new List<SimAction>(), null),
                    _ => unknown,
                };
            case ("CardPileCmd", "AddGeneratedCardToCombat" or "AddGeneratedCardsToCombat" or "AddToCombatAndPreview"):
            case ("ForgeCmd", "Forge"):
                return (MadeFrom(found, play), null);
            default:
                return unknown;
        }
    }

    /// <summary>
    /// A listener of the run whose class answers <paramref name="hook"/> with no model the simulator runs for it (a read one or a hand-written one):
    /// its class's name, or null when every one that answers it is followed.
    /// </summary>
    private static string? UnfollowedListener(Player me, ICombatState combat, string hook)
    {
        try
        {
            foreach (var model in me.RunState.IterateHookListeners(combat))
            {
                if (model.GetType().GetMethod(hook, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public) is not { } method || method.DeclaringType == typeof(AbstractModel)) continue;
                if (SimModels.Get(SimReaders.ModelName(model)) is not { } simModel || !simModel.Overrides(hook)) return model.GetType().Name;
            }
            return null;
        }
        catch
        {
            return "a listener";
        }
    }
}
