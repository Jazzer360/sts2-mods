using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// The turn's phase a read model asks (HookFact.TurnPhase, decision #436) is the game's PlayerTurnPhase by its numbers: SimTurnPhase holds the same names
/// at the same values on both branches, so a game update that adds or moves one fails here before a read model asks it wrong. Unceasing Top's
/// AfterHandEmptied reads its IsValidPhase ((uint)(phase - 2) &lt;= 2u) as the phase from AutoPrePlay to AutoPostPlay, the compiler's unsigned test whole.
/// </summary>
public class TurnPhaseTests
{
    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void TheSimulatorsPhasesAreTheGames(string branch)
    {
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var phase = BranchCode.Of(path).Assembly.GetTypes().Single(type => type.Name == "PlayerTurnPhase" && type.IsEnum);
        var game = phase.GetFields().Where(field => field.IsLiteral).Select(field => (field.Name, Value: Convert.ToInt32(field.GetRawConstantValue()))).ToList();
        var simulator = Enum.GetValues<SimTurnPhase>().Select(value => (Name: value.ToString(), Value: (int)value)).ToList();
        Assert.Equal(game, simulator);
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("main")]
    public void UnceasingTopsPhaseTestIsTheRangeItsCodeTests(string branch)
    {
        // Read whole on both branches (its hand-written model is kept for its tab: decision #436).
        var path = branch == "main" ? BranchCode.MainPath : BranchCode.BetaPath;
        if (!File.Exists(path)) return;
        var code = BranchCode.Of(path);
        var reading = code.HookReading(code.Assembly.GetTypes().Single(type => type.Name == RelicId.UnceasingTop.Name));
        Assert.True(reading.Whole, string.Join("; ", reading.Gaps));
        var program = Assert.Single(reading.Spec.Hooks, hook => hook.Hook == HookName.AfterHandEmptied);
        var draw = Assert.Single(program.Steps.OfType<DrawStep>());
        // The phase's test as the reader leaves it: not (phase - 2 < 0 or phase - 2 > 2), the unsigned jump past the draw whole.
        var text = System.Text.Json.JsonSerializer.Serialize<HookValue?>(draw.When, HookProgramJson.Options);
        Assert.True(text.Contains(nameof(HookFact.TurnPhase), StringComparison.Ordinal), text);
        Assert.Contains(nameof(HookFact.EventIsOwners), text, StringComparison.Ordinal);
        Assert.Contains("\"HookNot\"", text, StringComparison.Ordinal);
        Assert.Contains("\"" + nameof(HookOperation.Less) + "\"", text, StringComparison.Ordinal);
        Assert.Contains("\"" + nameof(HookOperation.Greater) + "\"", text, StringComparison.Ordinal);
    }
}
