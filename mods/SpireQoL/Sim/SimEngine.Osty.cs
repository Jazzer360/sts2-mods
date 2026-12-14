namespace SpireQoL.Sim;

/// <summary>Osty's HP, and card effects that aren't attacks: Capture Spirit's damage, Judgement's execution, Osty's death.</summary>
public static partial class SimEngine
{
    /// <summary>
    /// A player's Osty killed (CreatureCmd.Kill: Sacrifice's): all his HP lost, Hook.AfterCurrentHpChanged told it (Necro Mastery), then his
    /// death. Returns the HP he lost.
    /// </summary>
    internal static int OstyLoses(SimState state, int player, int amount)
    {
        var lost = OstyDrops(state, player, amount);
        if (lost <= 0) return 0;
        TellHpChanged(state, Who.OstyOf(player), -lost);
        OstyDeath(state, player, died: state.Player(player)!.OstyHp <= 0);
        AllyDeaths(state);
        return lost;
    }

    /// <summary>
    /// CreatureCmd.Kill of a living pet (Doom's kill of a doomed Osty or Wuppy: decision #621), as the game runs it for a creature that isn't a player:
    /// all its HP lost (Creature.LoseHpInternal), Hook.AfterCurrentHpChanged told it, then its death (no death prevention answers for a pet: Fairy in a
    /// Bottle's and Lizard Tail's ShouldDie hold back their owner's alone), Hook.AfterDeath told and whether it stays (PetDeath), then the deaths it
    /// brought. A projection follows no one's HP (decision #308).
    /// </summary>
    internal static void KillPet(SimState state, int pet)
    {
        var hp = PetHp(state, pet);
        if (hp <= 0 || state.Forecasting) return;
        var player = Who.PetOwnerOf(pet);
        if (Who.PetKindOf(pet) == PetKind.Osty)
        {
            OstyLoses(state, player, hp);
            return;
        }
        state.MutablePlayer(player).WuppyHp = 0;
        TellHpChanged(state, pet, -hp);
        PetDeath(state, pet);
        AllyDeaths(state);
    }

    /// <summary>
    /// A pet's death (CreatureCmd.Kill once its HP is 0, a pet's death never held back): Hook.AfterDeath told it (every listener, its own powers too,
    /// which go after it: decision #621), then whether it stays and the powers it keeps (PetDied). A projection follows no one's death (decision #308).
    /// </summary>
    private static void PetDeath(SimState state, int pet)
    {
        if (!state.Forecasting) TellDeath(state, pet, removalPrevented: false);
        PetDied(state, pet);
    }

    /// <summary>A player's Osty's HP goes down by up to <paramref name="amount"/> (Creature.LoseHpInternal), nothing told yet. Returns the HP he lost.</summary>
    private static int OstyDrops(SimState state, int player, int amount)
    {
        var simPlayer = state.Player(player);
        if (simPlayer == null || amount <= 0 || simPlayer.OstyHp <= 0) return 0;
        if (player != Who.You) simPlayer = state.MutableTeammate(Who.TeammateIndex(player));
        var lost = Math.Min(amount, simPlayer.OstyHp);
        if (!state.Forecasting) simPlayer.OstyHp -= lost; // a projection follows no one's HP (decision #308)
        return lost;
    }

    /// <summary>A player's Osty's id as a damage's target or a hit's receiver (Who.OstyOf: your Osty is Who.YourOsty).</summary>
    private static int OstyId(int player) => Who.OstyOf(player);

    /// <summary>
    /// What CreatureCmd.Damage tells of Osty's result once a damage's results are applied (its results loop): the fight's log has it first
    /// (CombatHistory.DamageReceived, with the player's: <see cref="RecordOstyHit"/>), then Hook.AfterCurrentHpChanged with his loss (Necro Mastery),
    /// Hook.AfterDamageGiven and, unless it killed him, Hook.AfterDamageReceived, each told of his result; then a death it caused. Any player's.
    /// </summary>
    private static void TellOstyHit(SimState state, int player, int? dealer, SimProps props, SimCard? card, int lost, bool killed)
    {
        TellHpChanged(state, Who.OstyOf(player), -lost);
        RecordAttackResult(state, Who.OstyOf(player), lost);
        if (Listeners(state).Count > 0)
        {
            var hit = new DamageEvent(dealer, Who.OstyOf(player), props, card, lost, Blocked: 0, Unblocked: lost, Killed: killed);
            foreach (var (model, listenerOwner) in Listeners(state)) model.AfterDamageGiven(state, listenerOwner, hit);
            if (!killed) foreach (var (model, listenerOwner) in Listeners(state)) model.AfterDamageReceived(state, listenerOwner, hit);
        }
        OstyDeath(state, player, died: killed);
        AllyDeaths(state);
    }

    /// <summary>
    /// His death once a damage or a kill took his last HP (<paramref name="died"/>: CreatureCmd.Kill after the results loop): PetDeath, Hook.AfterDeath
    /// told it then SimEngine.PetDied. Otherwise PetDied when his HP is 0 and he has powers.
    /// </summary>
    private static void OstyDeath(SimState state, int player, bool died)
    {
        if (died && state.Player(player) is { OstyHp: <= 0 }) PetDeath(state, Who.OstyOf(player));
        else if (state.Player(player) is { OstyHp: <= 0 } owner && (owner.OstyPowers.Count > 0 || owner.OstyShields)) PetDied(state, Who.OstyOf(player));
    }

    /// <summary>A player's Osty's DamageReceivedEntry (CombatHistory.DamageReceived of his result: its receiver Osty, the HP he lost, whether block took it all).</summary>
    private static void RecordOstyHit(SimState state, int player, SimProps props, int lost, bool fullyBlocked) => RecordDamageReceived(state, Who.OstyOf(player), props, lost, fullyBlocked);

    /// <summary>
    /// OstyCmd.Summon of <paramref name="amount"/> for <paramref name="player"/>, as the game runs it: the amount through Hook.ModifySummonAmount (every
    /// listener's, in order; none at 0); then Osty alive gains that much max HP and is healed by it (CreatureCmd.GainMaxHp: SetMaxHp, then Heal), Osty
    /// dead is revived (his max HP set to it, healed by it: CreatureCmd.SetMaxHp, Heal) and Hook.AfterOstyRevived told, and a player with no Osty
    /// yet gets one (PlayerCmd.AddPet, Die For You on him, then the same max HP and heal); then the fight's log records the summon
    /// (CombatHistory.Summoned) and Hook.AfterSummon is told. A heal of Osty tells AfterCurrentHpChanged a gain (TellHpChanged): Necro Mastery acts on a loss
    /// only, Red Skull on its owner's HP. <paramref name="log"/>: a read model's summon logs its tab's amount under its name (Devour Life, Sic 'Em),
    /// as its firing (<paramref name="firing"/>) or more of one.
    /// </summary>
    internal static IEnumerable<SimState> Summon(SimState state, int player, decimal amount, string? log = null, int? logOwner = null, bool firing = true)
    {
        if (state.Player(player) == null) return new[] { state };
        // Once the fight is ending (decision #469) the command goes on with no guard of its own, but its combat hooks reach no one
        // (Hook.IterateCombatHookListeners: ModifySummonAmount, AfterOstyRevived, AfterSummon), CreatureCmd.Heal returns for Osty (IsEnding and not a
        // player) and PowerCmd.Apply of Die For You returns: his max HP changes, and the fight's log has the summon.
        var ending = FightOver(state);
        if (!ending)
            foreach (var (model, owner) in Listeners(state))
                if (model.Overrides(nameof(SimModel.ModifySummonAmount))) amount = model.ModifySummonAmount(state, owner, player, amount);
        if (amount == 0m) return new[] { state };
        var summoned = (int)amount;
        var summoner = state.MutablePlayer(player);
        var revived = false;
        var added = false;
        if (summoner.OstyHp > 0)
        {
            // GainMaxHp: SetMaxHp(MaxHp + amount), then Heal by the change.
            if (summoner.OstyMaxHp != int.MaxValue) summoner.OstyMaxHp += summoned;
            if (!ending) summoner.OstyHp = (int)Math.Min(summoner.OstyMaxHp, (long)summoner.OstyHp + summoned);
        }
        else
        {
            revived = summoner.OstyShields; // a dead Osty stays in the fight with his powers that stay (Die For You)
            added = !revived;
            summoner.OstyShields = true;
            summoner.OstyMaxHp = summoned;
            if (!ending) summoner.OstyHp = summoned;
        }
        // The heal by it (CreatureCmd.Heal) tells AfterCurrentHpChanged his gain.
        if (summoned > 0 && !ending) TellHpChanged(state, Who.OstyOf(player), summoned);
        if (log != null && firing) state.LogFired(log, summoned, logOwner ?? player);
        else if (log != null) state.LogAmount(log, summoned, logOwner ?? player);
        if (ending)
        {
            Record(state, new HistoryEvent(HistoryKind.Summoned, player));
            return new[] { state };
        }
        IEnumerable<SimState> states = new[] { state };
        // A new Osty (PlayerCmd.AddPet) gets Die For You (PowerCmd.Apply<DieForYouPower>(osty, 1, null, null)), its listeners told.
        if (added) states = ApplyAndTell(state, applier: Who.None, Who.OstyOf(player), PowerId.DieForYou, amount: 1, debuff: false);
        if (revived) states = Then(states.ToList(), branch => Hook(branch, nameof(SimModel.AfterOstyRevived), (model, owner, copy) => model.AfterOstyRevived(copy, owner, player)));
        return Then(states.ToList(), branch =>
        {
            Record(branch, new HistoryEvent(HistoryKind.Summoned, player));
            return Hook(branch, nameof(SimModel.AfterSummon), (model, owner, copy) => model.AfterSummon(copy, owner, player, summoned));
        });
    }

    /// <summary>A card's summon (SummonAction): its amount for its summoner, the play's player unless it names another.</summary>
    private static void RunSummon(BranchSet branches, SummonAction summon) =>
        branches.Each(branch => Summon(branch, summon.Player ?? branch.CurrentPlay?.Owner ?? Who.You, summon.Amount));

    /// <summary>
    /// CreatureCmd.Heal of a player's Osty: up to his max HP, from 0 too (Creature.HealInternal sets his HP; a dead Osty comes back), then
    /// Hook.AfterCurrentHpChanged told his gain (TellHpChanged). A player with no Osty has nothing to heal.
    /// </summary>
    internal static void HealOsty(SimState state, int player, int amount)
    {
        // CreatureCmd.Heal returns once the fight is ending for a creature that isn't a player (decision #469).
        if (amount <= 0 || state.Player(player) is not { OstyShields: true } || FightOver(state)) return;
        var healed = state.MutablePlayer(player);
        healed.OstyHp = (int)Math.Min(healed.OstyMaxHp, (long)healed.OstyHp + amount);
        TellHpChanged(state, Who.OstyOf(player), amount);
    }

    private static void RunHeal(BranchSet branches, HealAction heal) => branches.Do(branch =>
    {
        var player = heal.Player ?? branch.CurrentPlay?.Owner ?? Who.You;
        if (heal.Osty) HealOsty(branch, player, heal.Amount);
        else Heal(branch, player, heal.Amount);
    });

    private static void RunGainMaxHp(BranchSet branches, GainMaxHpAction gainMaxHp) => branches.Do(branch =>
        GainMaxHp(branch, gainMaxHp.Player ?? branch.CurrentPlay?.Owner ?? Who.You, gainMaxHp.Amount));

    /// <summary>
    /// CreatureCmd.GainMaxHp of a player: SetMaxHp(MaxHp + amount) (Creature.SetMaxHpInternal, at most 999999999), then CreatureCmd.Heal of what
    /// it went up by, up to the new max (SimEngine.Heal). A projection follows no one's HP (decision #308); a player whose max HP the simulator
    /// doesn't keep (int.MaxValue: none read) or who died changes nothing.
    /// </summary>
    public static void GainMaxHp(SimState state, int player, int amount)
    {
        if (amount <= 0 || state.Forecasting || state.Player(player) is not { Died: false } gainer || gainer.MaxHp == int.MaxValue) return;
        var raised = state.MutablePlayer(player);
        var before = raised.MaxHp;
        raised.MaxHp = (int)Math.Min(999999999L, (long)raised.MaxHp + amount);
        Heal(state, player, raised.MaxHp - before);
    }

    private static void RunDamage(BranchSet branches, DamageAction damageAction) => branches.Each(branch =>
    {
        // Its targets: every hittable enemy as the command starts (CreatureCmd.Damage of a list: each in turn, the dead skipped, the deaths after
        // the last), or the one it names, or the play's target.
        var targets = damageAction.EveryEnemy ? branch.Targetable.Select(enemy => enemy.Id).ToList()
            : new List<int> { damageAction.TargetId ?? branch.CurrentPlay?.Target ?? Who.None };
        var spec = damageAction.Damage;
        var card = branch.CurrentPlay?.Card;
        var hit = false;
        // The players first, when it's dealt to every creature (the fight's allies before its enemies), dealt by you as the enemies' is.
        if (damageAction.Players is { } players)
            foreach (var player in players)
            {
                if (!branch.TakesPart(player) || player == Who.You && branch.You.Hp <= 0) continue;
                DamagePlayer(branch, damageAction.Source ?? "damage", player, spec.BaseFor(player), spec.Props, dealer: Who.You, card);
                hit = true;
            }
        foreach (var target in targets)
        {
            var enemy = branch.Enemy(target);
            if (enemy is not { Alive: true }) continue;
            var amount = spec.Fixed ? Math.Max(0, (int)spec.BaseFor(target))
                : ModifiedDamage(branch, spec.BaseFor(target), new DamageCtx(Who.You, target, spec.Props, card, branch.CurrentPlay), spec.TermsFor(target));
            if (amount > 0) Damage(branch, enemy, amount, Who.You, spec.Props, card);
            // Its DamageResult's WasTargetKilled, as an attack's hit records it (SimTest.AttackKilled: the play's last damage killed): as the damage left
            // it, read from the branch (the damage may have put a copy of it in place of the one read before: decision #545).
            branch.AttackKilled = branch.Enemy(target)!.Hp <= 0;
            hit = true;
        }
        if (!hit) return new[] { branch };
        AllyDeaths(branch);
        return DrainPending(branch);
    });

    /// <summary>
    /// A card calling a power's own command on each hittable enemy that has it, one after another (Outbreak: PoisonPower.Trigger on each enemy's
    /// poison), as the power's code runs it (ReadModel.RunCommand, decision #210), the deaths it causes handled after each. A power whose command
    /// isn't read makes the simulation unknown.
    /// </summary>
    private static IEnumerable<SimState> RunModelCommand(SimState state, string power, string method)
    {
        var model = SimModels.Get(power) as ReadModel;
        if (model == null || !model.HasCommand(method))
        {
            state.Unmodelled ??= $"{power}.{method} isn't read from its code: what it does isn't simulated";
            return new[] { state };
        }
        var id = new PowerId(power);
        IEnumerable<SimState> states = new[] { state };
        foreach (var enemyId in state.Targetable.Select(enemy => enemy.Id).ToList())
            states = Then(states.ToList(), branch =>
            {
                if (branch.Enemy(enemyId) is not { Alive: true } || !PowersOf(branch, enemyId).Has(id)) return new[] { branch };
                return Then(model.RunCommand(method, branch, enemyId).ToList(), after =>
                {
                    AllyDeaths(after);
                    return DrainPending(after);
                });
            });
        return states;
    }

    /// <summary>
    /// The game's preview of a creature's next poison tick (`GetPower&lt;PoisonPower&gt;()?.CalculateTotalDamageNextTurn() ?? 0`, what the play check holds the
    /// state after a play to): read from its code by Poison's read model (decision #562: ModelSpec.Numbers, a sum over TriggerCount's ticks of
    /// Hook.ModifyDamage through the engine's damage pipeline, cast once), on the state as it stands. None without the power, nor on a dead enemy, whose
    /// Poison went with its powers (Creature.RemoveAllPowersAfterDeath: the simulator keeps a dead enemy's powers for what reads them later), nor on a revived
    /// one, whose powers went as it came back. Null where its code wasn't read (a game update): no number to hold the game's to.
    /// </summary>
    internal static int? PoisonPreview(SimState state, int creature)
    {
        if (Who.IsEnemy(creature) && state.Enemy(creature) is not { Alive: true }) return 0;
        if (PowersOf(state, creature)[PowerId.Poison] <= 0) return 0;
        return SimModels.Get(PowerId.Poison.Name) is ReadModel poison ? poison.Number(PoisonPreviewMethod, state, creature) : null;
    }

    /// <summary>The method of PoisonPower whose number the preview is (NHealthBar shows it).</summary>
    internal const string PoisonPreviewMethod = "CalculateTotalDamageNextTurn";

    /// <summary>
    /// A power summed over a creature's living opponents (Sum(Where(CombatState.GetOpponentsOf(owner), c =&gt; c.IsAlive), a =&gt; a.GetPowerAmount&lt;T&gt;())):
    /// the living players and their living pets for an enemy, the living enemies for a player or a pet.
    /// </summary>
    internal static int OpponentsPowerAmount(SimState state, int creature, PowerId power)
    {
        var total = 0;
        if (Who.IsEnemy(creature))
            foreach (var id in state.PlayerIds)
            {
                var player = state.Player(id)!;
                if (player is { Hp: > 0, Died: false }) total += player.Powers[power];
                if (player.OstyHp > 0) total += player.OstyPowers[power];
                if (player.WuppyHp > 0) total += player.WuppyPowers[power];
            }
        else
            foreach (var enemy in state.Enemies)
                if (state.AliveAsAsked(enemy)) total += enemy.Powers[power]; // one a projection's loss may have killed, not at the least HP (decision #857)
        return total;
    }

    private static void RunExecute(BranchSet branches, ExecuteAction ex) => branches.Do(branch =>
    {
        // CreatureCmd.SetCurrentHp of it to 0 (Judgement's): its HP lost told (decision #424), then its death.
        if (branch.Enemy(branch.CurrentPlay?.Target ?? Who.None) is { Alive: true } enemy && !HpRollRead(branch, enemy, "an execute tests it") && enemy.Hp <= ex.Threshold)
        {
            var hp = enemy.Hp;
            branch.MutableEnemy(enemy.Id)!.Hp = 0;
            TellHpChanged(branch, enemy.Id, -hp);
        }
        AllyDeaths(branch);
    });
}
