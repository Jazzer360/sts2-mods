using MegaCrit.Sts2.Core.Models;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>How the adapter reads the game's powers into the simulator's (SimReaders.Powers, SimReaders.Read, SimReaders.Fields).</summary>
[Collection(GameFightCollection.Name)]
public class PowerReadTests
{
    [Fact]
    public void ATeammatesImpaledIsReadAsTheirCopy()
    {
        // Impaled is one instance per applier (InstancedPerApplier), read from its code (decision #477): each instance a copy of its own, its applier kept
        // with it and its own state (its hit counter, its arrows) read from it. A teammate's is theirs (a dev review once found their arrows read as
        // yours). Main has no Impaled (the Fool is beta's): nothing to read there.
        GameModels.EnsureLoaded();
        if (ModelDb.AllPowers.FirstOrDefault(power => power.GetType().Name == PowerId.Impaled.Name) is not { } canon) return;
        var read = Assert.IsType<ReadModel>(SimModels.Get(PowerId.Impaled.Name));
        var gameFight = new GameFight();
        var impaled = (PowerModel)canon.ToMutable();
        impaled.ApplyInternal(gameFight.Me.Creature, amount: 1);
        impaled.Applier = gameFight.Me.Creature;
        foreach (var applier in new[] { Who.Teammate(0), Who.You })
        {
            Assert.True(SimReaders.Powers(gameFight.Me.Creature, idOf: _ => applier).Has(SimEngine.Impaled));
            var fields = SimReaders.Fields(gameFight.Me.Creature.Powers, idOf: _ => applier);
            Assert.Equal(DataCreature.Of(applier), fields.DataOf(PowerId.Impaled.Name + "@1"));
            Assert.Equal(3, fields[read.CopyFieldKey(copy: 1, HookField.VarPrefix + "HitCounter")]);
            Assert.Equal(0, fields[read.CopyFieldKey(copy: 1, Procs.Programs.ProgramReader.OwnDataPrefix + "arrowSources.Count")]);
        }
    }
}
