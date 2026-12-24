using System.Text;
using System.Text.Json;
using Sts2Mods.Core.Diagnostics;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>A report's long values go to Sentry in parts it keeps whole (decision #896); issue-body.mjs puts them back together (its own tests).</summary>
public class ReportPartsTests
{
    /// <summary>What Sentry keeps of one extra (Relay's ExtraValue: max_bytes).</summary>
    private const int SentryKeeps = 16384;

    [Fact]
    public void AShortValueIsSentAsItIs() => Assert.Equal([("sim_state", "{}")], ReportParts.Of("sim_state", "{}"));

    [Fact]
    public void AnEmptyValueStaysOne() => Assert.Equal([("details", "")], ReportParts.Of("details", ""));

    [Fact]
    public void ALongValueGoesInPartsSentryKeepsWhole()
    {
        // JSON (its quotes escaped inside the event), lines, and characters of two, three and four bytes.
        var text = string.Concat(Enumerable.Repeat("{\"Name\":\"StrikeRegent\",\"é\":\"静默猎手\",\"🃏\":1}\n", 1500));
        var parts = ReportParts.Of("sim_state", text).ToList();
        Assert.True(parts.Count > 2);
        Assert.Equal(["sim_state", "sim_state__2", "sim_state__3"], parts.Take(3).Select(part => part.Name));
        Assert.Equal(text, string.Concat(parts.Select(part => part.Value)));
        var plain = new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        Assert.All(parts, part =>
        {
            Assert.True(Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(part.Value, plain)) < SentryKeeps);
            Assert.False(char.IsLowSurrogate(part.Value[0]));
        });
    }
}
