using System.Text.Json.Serialization;

namespace SpireQoL.Sim;

/// <summary>
/// A card play to simulate: the card play and what each play does as actions (Card, Before, Body, After: what the adapter builds),
/// and what the card's leaving your hand changes (HandCard, HandDelta, Draws...). It compiles to a script (SimScript.Of); the engine
/// only runs actions.
///
/// The summary fields below (hits as final numbers, block, poison, procs...) are a shorthand for tests and the single-player
/// golden: each compiles to the action the game would run, with its numbers fixed.
/// </summary>
public sealed class SimPlay
{
    /// <summary>
    /// Whom an attack hits: no one, one enemy, every enemy, a random one (a branch each), or the hittable enemy with the least HP as the attack
    /// starts, the first in the fight's order on a tie (LeastHp: Memento Mori's MinBy over HittableEnemies; no attack with none to hit).
    /// </summary>
    public enum Target { None, Single, All, Random, LeastHp }

    /// <summary>
    /// The play as a report carries it beside its start state (decision #853: a play check's report, so its play replays; SimState.ToJson's options),
    /// its aim in it (TargetId).
    /// </summary>
    public string ToJson() => System.Text.Json.JsonSerializer.Serialize(this, SimJson.Options);

    /// <summary>A play a report carried (ToJson), read back.</summary>
    public static SimPlay FromJson(string json) => System.Text.Json.JsonSerializer.Deserialize<SimPlay>(json, SimJson.Options)!;

    public string Name = "";
    /// <summary>
    /// What the play is aimed at: an enemy's id, a teammate (Who.Teammate), or no one (Who.None). The one place a play's target is kept
    /// (decision #84): the card play takes it when the script is built (SimScript.Of), and actions aimed at "the play's target"
    /// read it from there. Single hits, poison on the target, Capture Spirit, Judgement, and auto-plays picking a target.
    /// </summary>
    [JsonConverter(typeof(CreatureIdJson))]
    public int TargetId = Who.None;
    /// <summary>The card play (its hooks run around each play); null: a card named Name, Attack when IsAttack. Its Target is set from TargetId.</summary>
    public SimCardPlay? Card;
    /// <summary>
    /// A potion's use instead of a card play (decision #313): its body runs once between BeforePotionUsed and AfterPotionUsed, and nothing of a card
    /// play's runs (no card leaves a hand). Its Target is set from TargetId.
    /// </summary>
    public SimPotionUse? Potion;
    /// <summary>What each play does (OnPlay, then the enchantment's), in order.</summary>
    public List<SimAction> Body = new();
    /// <summary>
    /// The card upgraded, for its plays after a play upgrades it (CardCmd.Upgrade of the card in play: Razor Tooth); null when nothing on the
    /// board upgrades it or it plays once (SimAdapter.UpgradedVersion).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CardVersion? Upgraded;
    /// <summary>
    /// The card as it lands in its owner's draw or discard pile once played (its profile, the board read's: SimAdapter.FillDrawPile; the card it turns
    /// into, for one that transforms after its play), for a play from your hand: the discard pile, or the top of the draw pile where a listener sends
    /// it there (Rebound's, Nostalgia's), so a shuffle or a draw later in the simulation has it; null where it isn't read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimDrawCard? PileProfile;
    /// <summary>
    /// Where its own code sends it once played (decision #412: its GetResultLocationForCardPlay, read from its code), from each of the base's
    /// locations; null: its class doesn't change it. A base location missing from it is unknown (OwnResultUnknown says why).
    /// </summary>
    public IReadOnlyDictionary<SimResultLocation, SimResultLocation>? OwnResult;
    public string? OwnResultUnknown;
    /// <summary>
    /// The card as it lands in its owner's exhaust pile once played (its exhausted profile), on a board where that pile's cards are followed one by
    /// one (SimPileAutoPlays.ExhaustCards: Eidolon, Knife Trap), so an auto-play of them later in the simulation can pick it; null where it isn't read.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SimDrawCard? ExhaustProfile;
    /// <summary>Actions before the card play (the energy it spends) and after it (its own exhaust, events of the whole play).</summary>
    public List<SimAction> Before = new(), After = new();
    /// <summary>The card in your hand this play is (SimHandCard.Id): playing it takes it out of SimPlayer.AutoHand. 0 = none.</summary>
    public int HandCard;
    /// <summary>This play as another card's in your hand (a copy of it: SimHandCard.CopyWithId); the rest is shared, as it isn't changed.</summary>
    public SimPlay AsHandCard(int handCard)
    {
        var play = (SimPlay)MemberwiseClone();
        play.HandCard = handCard;
        return play;
    }
    /// <summary>This play as a card drawn as <paramref name="card"/> plays itself from your hand: it goes to your piles as the card drawn, unless its play changes it.</summary>
    public SimPlay AsDrawn(int handCard, SimDrawCard card)
    {
        var play = AsHandCard(handCard);
        if (Card?.Card is { GrowthUnread: false, Grows: 0m }) (play.PileProfile, play.ExhaustProfile) = (PileProfile ?? card, ExhaustProfile ?? card.Exhausted);
        return play;
    }
    /// <summary>This play played <paramref name="plays"/> times (a replay added to its card: SimHandCard.WithReplays); the rest is shared, as it isn't changed.</summary>
    public SimPlay WithPlays(int plays)
    {
        var play = (SimPlay)MemberwiseClone();
        play.Plays = plays;
        // A play built with its card play counts its plays there (SimScript.Of).
        if (play.Card is { } card) play.Card = card with { PlayCount = plays };
        return play;
    }
    /// <summary>This play of its card with <paramref name="affliction"/> on it (SimHandCard.WithAffliction, decision #891); the rest is shared, as it isn't changed.</summary>
    public SimPlay WithAffliction(SimAffliction affliction)
    {
        var play = (SimPlay)MemberwiseClone();
        if (Card is { } played) play.Card = played with { Card = played.Card with { Affliction = affliction } };
        return play;
    }
    /// <summary>This play doing <paramref name="body"/>, with these actions before and after it (SimEngine.WaysItMayGo: one way a replayed card may go); the rest is shared, as it isn't changed.</summary>
    public SimPlay Doing(IReadOnlyList<SimAction> before, IReadOnlyList<SimAction> body, IReadOnlyList<SimAction> after)
    {
        var play = (SimPlay)MemberwiseClone();
        (play.Before, play.Body, play.After) = (before.ToList(), body.ToList(), after.ToList());
        return play;
    }
    /// <summary>Cards it draws (the draw pile it leaves: I Am Invincible on top).</summary>
    public int Draws;
    /// <summary>An auto-play (CardPlay.IsAutoPlay): Pael's Eye doesn't count it as a card you played.</summary>
    public bool AutoPlay;
    /// <summary>Times the card plays (Sneaky reacts to each).</summary>
    public int Plays = 1;
    /// <summary>
    /// Your hand's size change as the play resolves: -1 for the card (0 played from a pile). The cards it draws or makes join your hand as they happen
    /// (SimEngine.RoomIn, decision #189); a positive count is the tests' shorthand for them.
    /// </summary>
    public int HandDelta = -1;
    /// <summary>
    /// What the card itself would do in your hand as the turn ends (a playable one: Beckon's HP loss, OnTurnEndInHand), which leaves your hand
    /// with it (SimPlayer.TurnEndCards lists the whole hand); null for any other card.
    /// </summary>
    public TurnEndCard? TurnEndLeaving;
    /// <summary>Ethereal cards in hand it plays (one less to exhaust at the end of the turn).</summary>
    public int FadingDelta;
    /// <summary>The card played where it's Ethereal only through a keyword pass, by its facts: it leaves SimPlayer.KeywordFading (decision #481). Null: none.</summary>
    public SimCard? KeywordFadingLeaves;
    public bool IsAttack;

    // ---- the shorthand (tests): each compiles to an action, numbers fixed

    public Target HitTarget = Target.None;
    /// <summary>Damage of one hit on each enemy (final numbers).</summary>
    public Dictionary<int, int> HitDamage = new();
    /// <summary>Hits per target (Single/All), or random hits in total (Random).</summary>
    public int Hits;
    /// <summary>Rain Shot: after its hit on the target, every other hittable enemy takes that hit's damage.</summary>
    public bool SplashFromTarget;
    /// <summary>Osty makes the attack.</summary>
    public bool ByOsty;
    public int BlockAmount;
    public int BlockGains;
    /// <summary>Block its enchantment gains after the card's own (Adroit): this many gains of this amount.</summary>
    public (int Gains, int Amount) EnchantmentBlock;
    /// <summary>A card aimed at a teammate: their index; the card's block (BlockToAlly) and channels (ChannelToAlly) go to them.</summary>
    public int AllyTarget = -1;
    public bool BlockToAlly;
    public bool ChannelToAlly;
    public List<OrbOp> OrbOps = new();
    public int AddPlating, AddJuggernaut, AddFeelNoPain, AddThorns, AddFlameBarrier;
    /// <summary>Damage to you once the card resolves (blockable, unpowered), in order.</summary>
    public List<(string Name, int Amount)> DamageToYou = new();
    /// <summary>HP the card costs you (unblockable, unpowered), HpCostTimes times, before its hits.</summary>
    public int HpCost, HpCostTimes;
    /// <summary>Poison applied to the target (Single) or to every enemy (All).</summary>
    public int Poison;
    public bool PoisonAll;
    /// <summary>Poison applied to a random enemy, RandomPoisonTimes times (Bouncing Flask).</summary>
    public int RandomPoison, RandomPoisonTimes;
    /// <summary>Focus applied to you (PowerCmd.Apply of FocusPower), this much, after its hits.</summary>
    public int FocusDelta;
    /// <summary>Judgement: the target dies if it's alive at or below this HP. 0: none.</summary>
    public int ExecuteAtOrBelow;
    /// <summary>Unblockable, unpowered damage to the target from a card that isn't an attack (Capture Spirit), per enemy id.</summary>
    public Dictionary<int, int> TargetDamage = new();
    /// <summary>It kills your Osty (Sacrifice, Bone Shards).</summary>
    public bool KillsOsty;
    /// <summary>Damage procs it sets off (unpowered, final numbers), in order, after it resolves.</summary>
    public List<ProcHit> Procs = new();
    /// <summary>Block procs it sets off: one entry per block gain.</summary>
    public List<int> ProcBlock = new();
}

/// <summary>Damage given as final numbers (test shorthand for a proc): unpowered, from you, to one enemy, every enemy or a random one.</summary>
public sealed class ProcHit
{
    public SimPlay.Target Spread;
    [JsonConverter(typeof(CreatureIdJson))]
    public int TargetId = Who.None;
    public Dictionary<int, int> Damage = new();
    public int Times = 1;
}

public sealed class OrbOp
{
    public enum Kind { EvokeFront, EvokeAllTwice, Channel, Slots }

    public Kind Operation;
    /// <summary>EvokeFront: how many times the front orb is evoked (removed after the last).</summary>
    public int Times = 1;
    /// <summary>Channel: the new orb (its values as given).</summary>
    public SimOrb? Orb;
    /// <summary>Slots: orb slots gained (up to 10) or lost (orbs past the new capacity are dropped from the back).</summary>
    public int Slots;
}

/// <summary>Damage given as final numbers (a proc in the test shorthand): unpowered, from you, no card; Times times.</summary>
public sealed record FixedHitsAction(SimPlay.Target Spread, [property: JsonConverter(typeof(CreatureIdJson))] int TargetId, IReadOnlyDictionary<int, int> Damage, int Times) : SimAction;

/// <summary>Blockable damage to you from an effect (unpowered; Galvanic-like in the test shorthand).</summary>
public sealed record HitYouAction(string Name, int Amount) : SimAction;

/// <summary>
/// Actions that run on a card play's first play only (the test shorthand gives a replay's totals at once; a test read on the board before
/// the play, which holds for its first play only: decision #311), and <see cref="LaterPlays"/> on each later play of a replay.
/// </summary>
public sealed record FirstPlayOnly(IReadOnlyList<SimAction> Actions) : SimAction
{
    /// <summary>What runs instead on a replay's later plays (null: nothing).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SimAction>? LaterPlays { get; init; }
}

/// <summary>
/// The card has left its owner's hand (Owner: you, or a teammate's auto-play): their hand's size, the hand Stampede and Simpleton
/// pick from, I Am Invincible's draw pile, Fading, attacks this turn, and Pael's Eye (a card played, not an auto-play, disarms it).
/// </summary>
public sealed record CardResolvedAction(int HandDelta, int HandCard, bool AutoPlay, int Draws, int FadingDelta, bool IsAttack) : SimAction
{
    public int Owner { get; init; } = Who.You;
    /// <summary>The card played where it's Ethereal only through a keyword pass, by its facts (SimPlayer.KeywordFading, decision #481). Null: none.</summary>
    public SimCard? KeywordFadingLeaves { get; init; }
    /// <summary>The card's type, which leaves the hand's Ethereal cards' types where it was one of them (FadingDelta; SimPlayer.FadingTypes, decision #445).</summary>
    public SimCardType FadingType { get; init; }
    /// <summary>The played card's own end-of-turn effect (SimPlay.TurnEndLeaving): gone from its owner's hand with it.</summary>
    public TurnEndCard? TurnEndLeaving { get; init; }
}

/// <summary>A script: the actions a play (or an auto-play, or a lead-in play) runs.</summary>
public sealed class SimScript
{
    public string Name = "";
    public List<SimAction> Actions = new();

    /// <summary>The card's own exhaust among what follows its play, and what that sets off of its own (Drum of Battle's energy): only where it goes to the exhaust pile.</summary>
    private static bool IsOwnExhaust(SimAction action, SimCard card) =>
        action is CardEventAction { Event: CardEvent.Exhausted, Card: { } exhausted } && exhausted.Name == card.Name || action is ExhaustedEnergyAction energy && energy.Card.Name == card.Name;

    /// <summary>
    /// A play as its script: the energy it spends, the card play (its actions on every play; the shorthand's on the first, as
    /// totals), what follows it, the card leaving your hand, then the shorthand's procs. <paramref name="fromPile"/>: auto-played from a pile
    /// (CardPlayAction.FromPile), and <paramref name="exhaustOnNextPlay"/> its ExhaustOnNextPlay set first (Havoc's).
    /// </summary>
    public static SimScript Of(SimPlay simPlay, bool fromPile = false, bool exhaustOnNextPlay = false)
    {
        var script = new SimScript { Name = simPlay.Name };
        script.Actions.AddRange(simPlay.Before);
        // A potion's use (decision #313): no card is played, so nothing of a card play's runs around its body.
        if (simPlay.Potion is { } potion)
        {
            var useBody = new List<SimAction>(simPlay.Body);
            var useShorthand = Shorthand(simPlay);
            if (useShorthand.Count > 0) useBody.Add(new FirstPlayOnly(useShorthand));
            script.Actions.Add(new PotionUseAction(potion with { Target = simPlay.TargetId }, useBody));
            script.Actions.AddRange(simPlay.After);
            return script;
        }
        var play = simPlay.Card is { } card ? card with { Target = simPlay.TargetId } : new SimCardPlay(new SimCard(simPlay.Name, simPlay.IsAttack ? SimCardType.Attack : SimCardType.Skill), Who.You, simPlay.TargetId, PlayIndex: 0,
            Math.Max(1, simPlay.Plays), simPlay.AutoPlay);
        // Its count is the plays the simulator doesn't decide itself (SimPlay.Plays), and its models' (Echo Form) as it starts.
        var body = new List<SimAction>(simPlay.Body);
        var shorthand = Shorthand(simPlay);
        if (shorthand.Count > 0) body.Add(new FirstPlayOnly(shorthand));
        script.Actions.Add(new CardPlayAction(play, body) { FromHand = simPlay.HandCard != 0, HandCard = simPlay.HandCard, CountByModels = true, Upgraded = simPlay.Upgraded,
            FromPile = fromPile, ExhaustOnNextPlay = exhaustOnNextPlay, PileProfile = simPlay.PileProfile, ExhaustProfile = simPlay.ExhaustProfile,
            OwnResult = simPlay.OwnResult, OwnResultUnknown = simPlay.OwnResultUnknown,
            OwnExhaust = play.Card.ExhaustsSelf ? simPlay.After.Where(action => IsOwnExhaust(action, play.Card)).ToList() : null });
        script.Actions.AddRange(play.Card.ExhaustsSelf ? simPlay.After.Where(action => !IsOwnExhaust(action, play.Card)) : simPlay.After);
        script.Actions.Add(new CardResolvedAction(simPlay.HandDelta, simPlay.HandCard, simPlay.AutoPlay, simPlay.Draws, simPlay.FadingDelta, simPlay.IsAttack) { Owner = play.Owner, KeywordFadingLeaves = simPlay.KeywordFadingLeaves, FadingType = play.Card.Type, TurnEndLeaving = simPlay.TurnEndLeaving });
        if (simPlay.RandomPoison > 0 && simPlay.RandomPoisonTimes > 0)
            script.Actions.Add(new ApplyPowerAction(PowerId.Poison, simPlay.RandomPoison) { To = ApplyPowerAction.Where.RandomEnemy, Times = simPlay.RandomPoisonTimes, Debuff = true });
        foreach (var proc in simPlay.Procs) script.Actions.Add(new FixedHitsAction(proc.Spread, proc.TargetId, proc.Damage, proc.Times));
        foreach (var amount in simPlay.ProcBlock) script.Actions.Add(new GainBlockAction(Times: 1, amount, SimProps.Unpowered) { Fixed = true });
        return script;
    }

    /// <summary>The shorthand's actions, in the order a card does them: HP cost, hits, direct damage and executions, orbs, block, Osty, damage to you, powers and poison, Focus.</summary>
    private static List<SimAction> Shorthand(SimPlay play)
    {
        var actions = new List<SimAction>();
        for (var i = 0; i < play.HpCostTimes && play.HpCost > 0; i++) actions.Add(new LoseHpAction(play.HpCost));
        if (play.Hits > 0 && play.HitTarget != SimPlay.Target.None)
        {
            actions.Add(new AttackAction(play.Hits, play.HitTarget, new DamageSpec(Base: 0m, SimProps.Move) { BaseOn = Decimals(play.HitDamage), Fixed = true })
            {
                TargetId = play.HitTarget == SimPlay.Target.Single ? play.TargetId : Who.None,
                ByOsty = play.ByOsty,
                Splash = play.SplashFromTarget,
            });
        }
        if (play.TargetDamage.Count > 0)
            actions.Add(new DamageAction(new DamageSpec(Base: 0m, SimProps.Unblockable | SimProps.Unpowered) { BaseOn = Decimals(play.TargetDamage), Fixed = true }));
        if (play.ExecuteAtOrBelow > 0) actions.Add(new ExecuteAction(play.ExecuteAtOrBelow));
        foreach (var orbOp in play.OrbOps)
        {
            if (orbOp.Operation == OrbOp.Kind.Channel && play.ChannelToAlly && play.AllyTarget < 0) continue; // no teammate to channel into
            actions.Add(orbOp.Operation switch
            {
                OrbOp.Kind.Channel => new OrbAction(OrbAction.Op.Channel) { Values = orbOp.Orb, To = play.ChannelToAlly ? Who.Teammate(play.AllyTarget) : Who.You },
                OrbOp.Kind.EvokeFront => new OrbAction(OrbAction.Op.EvokeFront) { Times = orbOp.Times },
                OrbOp.Kind.EvokeAllTwice => new OrbAction(OrbAction.Op.EvokeAllTwice),
                _ => new OrbAction(OrbAction.Op.Slots) { Slots = orbOp.Slots },
            });
        }
        // The card's block goes to the targeted teammate (none aimed at: to no one, never to you).
        if (play.BlockGains > 0 && !(play.BlockToAlly && play.AllyTarget < 0))
            actions.Add(new GainBlockAction(play.BlockGains, play.BlockAmount, SimProps.Move) { Fixed = true, To = play.BlockToAlly ? Who.Teammate(play.AllyTarget) : Who.You });
        if (play.EnchantmentBlock.Gains > 0) actions.Add(new GainBlockAction(play.EnchantmentBlock.Gains, play.EnchantmentBlock.Amount, SimProps.Move) { Fixed = true });
        if (play.KillsOsty) actions.Add(new KillOstyAction());
        foreach (var (name, amount) in play.DamageToYou) actions.Add(new HitYouAction(name, amount));
        void You(PowerId power, int amount)
        {
            if (amount != 0) actions.Add(new ApplyPowerAction(power, amount) { To = ApplyPowerAction.Where.You });
        }
        You(PowerId.Plating, play.AddPlating);
        You(PowerId.Juggernaut, play.AddJuggernaut);
        You(PowerId.FeelNoPain, play.AddFeelNoPain);
        You(PowerId.Thorns, play.AddThorns);
        You(PowerId.FlameBarrier, play.AddFlameBarrier);
        if (play.Poison > 0 && (play.PoisonAll || play.TargetId >= 0))
            actions.Add(new ApplyPowerAction(PowerId.Poison, play.Poison) { To = play.PoisonAll ? ApplyPowerAction.Where.AllEnemies : ApplyPowerAction.Where.Target, Debuff = true });
        // Focus is a power like the others (decision #631): through the amount's passes, told to AfterPowerAmountChanged's listeners.
        You(PowerId.Focus, play.FocusDelta);
        return actions;
    }

    private static Dictionary<int, decimal> Decimals(Dictionary<int, int> byTarget) => byTarget.ToDictionary(entry => entry.Key, entry => (decimal)entry.Value);
}
