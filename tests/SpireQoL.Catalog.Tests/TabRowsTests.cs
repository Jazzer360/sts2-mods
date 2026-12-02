using System.Text;
using SpireQoL.Menu;
using SpireQoL.Sim;
using Xunit;

namespace SpireQoL.Catalog.Tests;

/// <summary>
/// What each Proc Tags row shows of its bonus (SourceEntry.Shows: decision #244), as the simulator's tests read it (ReadModels/tab-rows.json: the
/// rows that say otherwise than TabShows.Default). The tests run the tab rules the game shows with the rows' own display configuration, so the file
/// is the catalog's (SPIREQOL_UPDATE_SNAPSHOT=1 regenerates it).
/// </summary>
public class TabRowsTests
{
    private static string TabRowsFile => Path.Combine(HookProgramTests.RepoRoot(), "tests", "SpireQoL.Sim.Tests", "ReadModels", "tab-rows.json");

    /// <summary>The rows that show otherwise than the default, by class, as the file holds them.</summary>
    internal static string Text()
    {
        var rows = SettingsCatalog.Sources.Where(source => source.TagPrefix == "proc:" && source.Tag != null && source.Shows != TabShows.Default)
            .OrderBy(source => source.Type, StringComparer.Ordinal).ToList();
        var text = new StringBuilder("{\n");
        for (var i = 0; i < rows.Count; i++)
            text.Append($"  \"{rows[i].Type}\": \"{rows[i].Shows}\"{(i < rows.Count - 1 ? "," : "")}\n");
        return text.Append("}\n").ToString();
    }

    [Fact]
    public void TheSimulatorTestsReadTheRowsAsTheCatalogHasThem()
    {
        var actual = Text();
        if (Environment.GetEnvironmentVariable("SPIREQOL_UPDATE_SNAPSHOT") == "1")
        {
            File.WriteAllText(TabRowsFile, actual);
            return;
        }
        Assert.True(File.Exists(TabRowsFile), $"missing {TabRowsFile}: generate it with SPIREQOL_UPDATE_SNAPSHOT=1");
        Assert.True(File.ReadAllText(TabRowsFile).ReplaceLineEndings("\n") == actual,
            $"{TabRowsFile} isn't what the settings rows show: regenerate it with SPIREQOL_UPDATE_SNAPSHOT=1");
    }

    [Fact]
    public void TheBonusRowsShowWhatTheOwnerDecided()
    {
        // Decisions #244, #245, #249: each row's directions and default.
        var expected = new Dictionary<string, (TabShows Shows, bool On)>(StringComparer.Ordinal)
        {
            ["ParryingShield"] = (TabShows.SetsUp, true),
            ["Orichalcum"] = (TabShows.GivesUp, true),
            ["FakeOrichalcum"] = (TabShows.GivesUp, true),
            ["CloakClasp"] = (TabShows.GivesUp | TabShows.Reduces, false),
            ["ObsidianVice"] = (TabShows.GivesUp | TabShows.Reduces, false),
            ["ScreamingFlagon"] = (TabShows.SetsUp, true),
            ["HailstormPower"] = (TabShows.Default | TabShows.SetsUpByChance, true),
        };
        foreach (var (type, (shows, on)) in expected)
        {
            var row = Assert.Single(SettingsCatalog.Sources, source => source.Type == type && source.TagPrefix == "proc:");
            Assert.NotNull(row.Tag);
            Assert.Equal(shows, row.Shows);
            Assert.Equal(on, row.TagDefault);
            Assert.Equal(!on, SettingsCatalog.TabsOffByDefault.Contains("proc:" + type));
            // What crosses it is the row's text's: a row showing only a warning is a crossed row.
            Assert.Equal((shows & TabShows.SetsUp) == 0, row.Tag!.StartsWith(SettingsCatalog.CrossedPrefix, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void ACrossedTabWithAKeyOfItsOwnIsSwitchedOnItsSourcesRow()
    {
        // Decision #432: a source whose row shows TabShows.CrossedOwnKey puts its crossed tabs under "proc:<Class>:crossed" (CardTabs.KeyOf). Decision
        // #453: its own row says what that tag marks and its checkbox switches both keys, each known to the catalog; a row saying so sends its tabs there.
        var own = SettingsCatalog.Sources.Where(source => source.TagPrefix == "proc:" && (source.Shows & TabShows.CrossedOwnKey) != 0).ToList();
        Assert.Equal(own, SettingsCatalog.Sources.Where(source => source.CrossedTag != null).ToList());
        Assert.Equal(new[] { "RedSkull" }, own.Select(source => source.Type).ToArray());
        foreach (var source in own)
        {
            var crossedKey = CardTabs.KeyOf(source.Type, crossed: true, source.Shows);
            Assert.Equal(new[] { "proc:" + source.Type, crossedKey }, source.TagKeys);
            Assert.NotEqual(source.TagKey, crossedKey);
            Assert.Equal(source.Type, CardTabs.SourceClassOf(crossedKey));
            Assert.True(SettingsCatalog.IsKnownTabKey(crossedKey));
            Assert.True(source.TagDefault);
            Assert.DoesNotContain(crossedKey, SettingsCatalog.TabsOffByDefault);
            Assert.Single(SettingsCatalog.Sources, sourceEntry => sourceEntry.Type == source.Type && sourceEntry.TagPrefix == "proc:");
        }
    }

    [Fact]
    public void ARowShowsSomething()
    {
        // A row whose tab shows none of its bonus's directions would be a switch for nothing.
        Assert.DoesNotContain(SettingsCatalog.Sources, source => source.Tag != null && source.Shows == TabShows.None);
    }
}
