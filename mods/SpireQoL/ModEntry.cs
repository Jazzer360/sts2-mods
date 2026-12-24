using Godot;
using MegaCrit.Sts2.Core.Modding;
using SpireQoL.Cards;
using SpireQoL.Features;
using Sts2Mods.Core;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Settings;
using Sts2Mods.Core.Ui;

namespace SpireQoL;

/// <summary>
/// Entry point. The game calls the static method named in [ModInitializer] once at load.
/// (Without this attribute the game would just call Harmony.PatchAll on the assembly,
/// which would apply every patch with no per-feature isolation.)
/// </summary>
[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string Id = "SpireQoL";
    /// <summary>reporting.json as read at startup: the report floor and the listed gameplay mods (decisions #81, #97).</summary>
    private static Sts2Mods.Core.Diagnostics.ReportFloor? _floor;

    public static ModLog Log { get; } = new(Id);

    /// <summary>
    /// Developer mode (QolSettings.DevMode, decision #108): the developer's own game. Set at load from the setting, or else from the
    /// marker file their builds install beside the DLL.
    /// </summary>
    public static bool DevMode { get; private set; }

    /// <summary>The marker file a developer's install leaves beside the DLL (Directory.Build.targets, scripts/release.ps1).</summary>
    public const string DevMarker = Id + ".dev";
    public static FeatureHost Features { get; } = new(Id, Log);

    public static void Initialize()
    {
        Log.Info($"loading v{typeof(ModEntry).Assembly.GetName().Version}");
        // Harmony's emit helpers made ready on the game's thread before any worker reads the game's code (decision #391).
        if (!Diagnostics.GameCode.MakeEmitReady()) Log.Warn("Harmony's code reading couldn't be made ready at load; each read tries again");

        var settingsPath = JsonSettingsFile<QolSettings>.DefaultPathFor(typeof(ModEntry), Id);
        // A settings file there already: a player from before (the first-run setup is for new ones: MigrateSettings).
        var hadSettings = File.Exists(settingsPath);
        var settingsFile = new JsonSettingsFile<QolSettings>(settingsPath, Log);
        var settings = settingsFile.Load();
        MigrateLayout(settings);
        MigrateTabs(settings);
        MigrateSettings(settings, hadSettings);
        Sim.SimAdapter.IncludeTeammates = settings.MultiplayerPredictions;
        Combat.TurnEndModel.CountTeammateHands = settings.TeammateHands;
        DevMode = settings.DevMode ?? File.Exists(Path.Combine(Path.GetDirectoryName(typeof(ModEntry).Assembly.Location) ?? "", DevMarker));
        Log.DetailsToGameLog = DevMode;
        if (DevMode) Log.Info($"dev mode on ({(settings.DevMode == true ? "DevMode in the settings file" : DevMarker + " beside the DLL")})");
        StartReadingCode();

        var host = new OverlayHost(Id, Log)
        {
            UnlockLayoutKey = ParseKey(settings.UnlockLayoutKey, Key.F8),
            HideAllKey = ParseKey(settings.HideAllKey, Key.F9),
        };
        host.LayoutChanged += settingsFile.Save;
        host.SuppressWhen = Sts2State.IsScreenOpenOverCombat;
        host.CardChoiceWhen = Sts2State.IsCardChoiceOverCombat;
        host.WidgetUnderlay = Sts2State.WidgetUnderlay; // widgets draw under the cards in hand

        var ctx = new QolContext(settingsFile, host);

        // Error reporting: crashes and audit mismatches go to Sentry with the game state attached.
        var version = typeof(ModEntry).Assembly.GetName().Version?.ToString(3) ?? "?";
        var reporter = Sts2Mods.Core.Diagnostics.ErrorReporter.Init(Diagnostics.ReportingConfig.Dsn, settings.ReportErrors, $"spireqol@{version}", Log);
        reporter.Tags["mod_version"] = version;
        // The developer's own game: its reports and session summaries are told apart from players' (the session metrics skip them).
        if (DevMode) reporter.Tags["dev"] = "true";
        try { reporter.Tags["game_version"] = MegaCrit.Sts2.Core.Nodes.NGame.GetGameVersion(); } catch { }
        // Multiplayer reports have their own budget: a noisy co-op session can't crowd out single-player ones.
        reporter.BudgetKey = () => Sts2State.Combat is { } combat && combat.Players.Count > 1 ? "multiplayer" : "single";
        // Who's in the fight: tells multiplayer reports apart (players 2-4, every player's character, yours first).
        reporter.TagProvider = () =>
        {
            var tags = new Dictionary<string, string>();
            // Every other loaded mod, and the ones among them that change the game (a crash is sent with those loaded only when
            // none of their code is in it: decision #96).
            static string Short(IReadOnlyList<string> mods)
            {
                var list = mods.Count == 0 ? "none" : string.Join(", ", mods);
                return list.Length <= 200 ? list : list[..197] + "...";
            }
            tags["other_mods"] = Short(Sts2Mods.Core.Game.OtherMods.Loaded(typeof(ModEntry).Assembly));
            tags["gameplay_mods"] = Short(Sts2Mods.Core.Game.OtherMods.Gameplay(typeof(ModEntry).Assembly, _floor?.GameplayMods));
            if (Sts2State.Combat is { } combat && Sts2State.Me is { } me)
            {
                var players = combat.Players.ToList();
                tags["players"] = players.Count.ToString();
                tags["characters"] = string.Join(", ", players.OrderBy(player => player == me ? 0 : 1).Select(player => player.Character.GetType().Name));
            }
            return tags;
        };
        reporter.ContextProvider = () => Diagnostics.Snapshot.Capture(ctx);
        // Predictions model the unmodded game: with another mod that changes it (affects_gameplay, or adds cards,
        // relics, powers or monsters), its mechanics would show up as our mismatches, so no mismatch is sent. A crash is still
        // sent then, unless that mod's code is in its stack (decision #96): our code failing on a modded game is ours to fix.
        // A build older than reporting.json's floor sends nothing: its reports are about code rewritten since (decision #81).
        var floor = Sts2Mods.Core.Diagnostics.ReportFloor.Start(SpireQoL.Features.UpdateNoticeFeature.Repo, Id,
            typeof(ModEntry).Assembly.GetName().Version ?? new Version(0, 0, 0), Log);
        _floor = floor;
        reporter.SkipReason = floor.SkipReason;
        static string? GameplayMods() => Sts2Mods.Core.Game.OtherMods.Gameplay(typeof(ModEntry).Assembly, _floor?.GameplayMods) is { Count: > 0 } other
            ? "other mods that change the game are loaded (" + string.Join(", ", other) + ")"
            : null;
        reporter.MismatchSkipReason = GameplayMods;
        reporter.CrashSkipReason = ex => GameplayMods() is { } why
            && Sts2Mods.Core.Game.OtherMods.InStack(ex, typeof(ModEntry).Assembly, Id + ".") is { } mod
                ? $"{why}, and {mod}'s code is in the crash"
                : null;
        AppDomain.CurrentDomain.ProcessExit += (_, _) => reporter.Flush();
        // A model read at the reviewed builds whose hooks this game's code no longer reads: reported once the read is over (now, or SimWait.Models).
        Sim.ReadModels.Report();
        Sts2State.Init(Log);
        // A private member a rule reads is gone (a game update renamed it): the rule silently uses its
        // fallback, so say so once, in the log and as a report.
        Sts2State.MissingMember += (type, member) =>
        {
            Log.Warn($"game member not found: {type}.{member} (a rule reading it uses its fallback)");
            reporter.Mismatch("api", $"Game member not found: {type}.{member}", new[] { "missing-member", type, member },
                $"Sts2State.Private couldn't find {type}.{member}. A game update probably renamed or removed it; the rule reading it is using its fallback value.");
        };

        Sts2State.UnreadableMember += (type, member, error) =>
        {
            Log.Warn($"game member unreadable: {type}.{member} ({error}; a rule reading it uses its fallback)");
            reporter.Mismatch("api", $"Game member unreadable: {type}.{member}", new[] { "unreadable-member", type, member },
                $"Sts2State.Private found {type}.{member} but couldn't read it ({error}). A game update probably changed its type; the rule reading it is using its fallback value.");
        };

        // Order matters for card decorations: later features add badges after earlier ones.
        // The reminders outside fights: one feature per place they show, sharing their rules and state (decision #185).
        var reminders = new RunReminders(ctx);
        IFeature[] features =
        {
            new CardIndicatorsFeature(ctx),
            new EtherealFadeFeature(ctx),
            new RelicCountersFeature(ctx),
            new ProcIndicatorsFeature(ctx),
            new IncomingDamageFeature(ctx),
            new TeammateIncomingDamageFeature(ctx),
            new ShuffleWarningFeature(ctx),
            new RewardTagsFeature(reminders),
            new EventRemindersFeature(reminders),
            new ShopRemindersFeature(reminders),
            new MapRemindersFeature(reminders),
            new PotionTabsFeature(ctx),
            new RestPreviewFeature(ctx),
            new DeathSkullFeature(ctx),
            new ExplorationProgressFeature(ctx),
            new IntentForecastFeature(ctx),
            new IntentDetailsFeature(ctx),
            new PlayPreviewFeature(ctx),
            new UpdateNoticeFeature(),
            new Diagnostics.ForecastAudit(),
            new Diagnostics.ProcAudit(ctx),
            new Diagnostics.CoverageWatch(ctx),
            new Telemetry.SessionWatch(), // after the audits: a frame's checks are posted before its turn or fight changes
        };
        foreach (var feature in features) Features.Add(feature);

        // A feature split out of another starts as that one was (decision #185).
        QolSettings.CarryOverSplitFeatures(settings.Features);
        Features.ApplyAll(feature => settings.Features.TryGetValue(feature.Id, out var on) ? on : feature.EnabledByDefault);

        // Write every feature id into settings so players can see what can be toggled.
        foreach (var feature in features)
        {
            settings.Features.TryAdd(feature.Id, feature.EnabledByDefault);
        }
        settingsFile.Save();

        // Features switched off are still attached, just skipped each frame, so the settings menu
        // can turn them on and off while the game runs (host.FeatureEnabled).
        var defaults = features.ToDictionary(feature => feature.Id, feature => feature.EnabledByDefault);
        host.FeatureEnabled = id => settings.Features.TryGetValue(id, out var on) ? on : !defaults.TryGetValue(id, out var byDefault) || byDefault;
        foreach (var feature in features)
        {
            if (feature is IFrameFeature frame && Features.States[feature.Id] != FeatureState.Failed)
            {
                host.AddFeature(feature.Id, frame);
            }
        }

        var menu = new Menu.SettingsMenu(ctx, Features, host);
        foreach (var notice in features.OfType<UpdateNoticeFeature>()) notice.OpenSettings = menu.Open;
        host.AddHotkey(ParseKey(settings.SettingsKey, Key.F10), menu.Toggle);
        host.AddLateFrame("settings-menu", menu.OnFrame);
        host.AddLateFrame("preload-watch", Cards.GamePreload.Watch);
        // Whether the fight's state went back (decision #852), started over out of a fight whichever audits are on.
        host.AddLateFrame("fight-timeline", Diagnostics.FightRestore.AfterFrame);
        // Whether the run went back (decision #854: a restore through the menu), kept across the menu, started over for each run.
        host.AddLateFrame("run-timeline", Diagnostics.RunRestore.AfterFrame);
        Menu.SettingsCatalog.Check(Log);

        Combat.TurnEndModel.PartTime = host.AddPartTime;
        var renderer = new CardOverlayRenderer(host, ctx.Decor);
        host.AddLateFrame("card-tabs", renderer.Render);

        // New tab kinds are written into settings as they first appear (so the file lists every
        // tab that can be turned off). Save at most every few seconds.
        ulong lastSave = 0;
        var warnedKeys = new HashSet<string>();
        host.AddLateFrame("settings-save", () =>
        {
            if (!settings.TabsDirty) return;
            var now = Time.GetTicksMsec();
            if (now - lastSave < 3000) return;
            lastSave = now;
            settings.TabsDirty = false;
            settingsFile.Save();
            foreach (var key in settings.Tabs.Keys)
            {
                if (!key.EndsWith(":*", StringComparison.Ordinal) && !Menu.SettingsCatalog.IsKnownTabKey(key) && warnedKeys.Add(key))
                {
                    Log.Warn($"tab kind {key} isn't in the settings menu catalog (Menu/SettingsCatalog.cs); it's listed under Card tags > Other");
                }
            }
        });
        // Dev mode (decision #108): the dev dashboard's files. Nothing at all for players.
        Telemetry.DevDashboard.Start(host, settings, features.ToDictionary(feature => feature.Id, feature => feature.DisplayName));
        host.Start();
    }

    /// <summary>
    /// Reads the game's code the simulator needs, once a launch, on workers so neither the launch nor a fight waits on the game's thread: the
    /// powers, relics and the other models read from their code (decision #195; a prediction waits for them: SimWait.Models), and every card's
    /// program (decision #182; a card a fight asks for before its turn is read then), and what a fight's first frames did the first time
    /// (decision #254). How long each took goes to the dev log.
    /// </summary>
    private static void StartReadingCode()
    {
        var modelsWatch = System.Diagnostics.Stopwatch.StartNew();
        Sim.SimModels.StartReading(Sim.ReadModels.Specs, Sim.ReadModels.PowerRules, Sim.ReadModels.TurnEndGaps, Sim.ReadModels.TurnStartGaps, Sim.ReadModels.Listening).ContinueWith(reading =>
        {
            if (reading.IsCompletedSuccessfully) Log.Detail($"[load] {Sim.SimModels.Count} models read from the game's code in {modelsWatch.ElapsedMilliseconds} ms");
        }, TaskScheduler.Default);
        Task.Run(() =>
        {
            var cardsWatch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var count = Procs.Programs.CardPrograms.ReadAll(Diagnostics.CoverageLedger.ModelTypes().Where(type => typeof(MegaCrit.Sts2.Core.Models.CardModel).IsAssignableFrom(type)));
                Log.Detail($"[load] {count} card programs read from the game's code in {cardsWatch.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                // Each card's read already falls back to an empty program; this is the listing failing. Fights read their cards as they ask.
                Log.Warn($"reading the card programs at load failed: {ex.GetType().Name}: {ex.Message}");
            }
        });
        // Every event's options (decision #352), once the game has made its models (a curse is told by its card): an option shown later only looks its
        // reading up; one shown before (or one whose reading needs what it shows) is read on a worker then.
        Task.Run(() =>
        {
            try
            {
                var waited = System.Diagnostics.Stopwatch.StartNew();
                while (!GameInitialized() && waited.ElapsedMilliseconds < 600_000) Thread.Sleep(200);
                var optionsWatch = System.Diagnostics.Stopwatch.StartNew();
                var options = SpireQoL.Features.RunReminders.ReadAllOptions();
                Log.Detail($"[load] {options} event options read from the game's code in {optionsWatch.ElapsedMilliseconds} ms");
            }
            catch (Exception ex)
            {
                // Each option is read as it's shown instead.
                Log.Warn($"reading the event options at load failed: {ex.GetType().Name}: {ex.Message}");
            }
        });
        // The readers of the game's nodes these make as they're first used (Harmony's, generated code): the first fight's first frame made them.
        foreach (var previews in new[] { typeof(Combat.PlayPreview), typeof(Combat.PotionPreview) })
        {
            try { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(previews.TypeHandle); }
            catch (TypeInitializationException ex) { Log.Warn($"{previews.Name} can't read the game's nodes: {ex.InnerException?.Message}"); }
        }
        // What a fight's first frames did on the game's thread the first time (decision #254): the code its first board read asks (monsters'
        // moves, powers' and monsters' hooks, the log's questions), how a state is written for its key, and the mod's own code compiled. A
        // thread below the game's, so the launch doesn't wait on it; a fight that comes first reads what it asks then, as before.
        new Thread(() =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var programs = Sim.SimAdapter.ReadFightCode(Diagnostics.CoverageLedger.ModelTypes().ToList());
                var readMs = watch.ElapsedMilliseconds;
                var stateTypes = Sim.SimJson.Warm().Count;
                var methods = FirstUse.Compile(typeof(ModEntry).Assembly);
                // A made-up fight through the engine: what compiling doesn't make (its generic code on value types, its first-use state).
                _ = Sim.SimWarmUp.Run();
                Log.Detail($"[load] {programs} fight programs read in {readMs} ms; {stateTypes} state types written, {methods} methods compiled and a made-up fight run in {watch.ElapsedMilliseconds - readMs} ms");
            }
            catch (Exception ex)
            {
                // Each read is the same cache a fight asks: what wasn't read here is read then.
                Log.Warn($"getting the fight's code ready at load failed: {ex.GetType().Name}: {ex.Message}");
            }
        }) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "SpireQoL first use" }.Start();
    }

    /// <summary>OneTimeInitialization._state: Done once the game's deferred start-up (its models' Preload) has run (both branches).</summary>
    private static readonly System.Reflection.FieldInfo? InitState = Sts2Mods.Core.Game.ReflectedMembers.StartUpState.Field();

    /// <summary>The game has made and preloaded its models (its OneTimeInitialization is Done); true when that can't be read (then the reading goes ahead).</summary>
    private static bool GameInitialized()
    {
        try { return InitState?.GetValue(null) is not { } state || state.ToString() == "Done"; }
        catch { return true; }
    }

    /// <summary>Resets saved positions whose defaults changed, so players get the new defaults.</summary>
    private static void MigrateLayout(QolSettings settings)
    {
        if (settings.LayoutVersion < 2)
        {
            // 0.3.0: Incoming Damage moved under the player's HP; Shuffle Warning lost its widget.
            settings.Widgets.Remove("incoming-damage");
            settings.Widgets.Remove("shuffle-warning");
        }
        if (settings.LayoutVersion < 3)
        {
            // 0.4.0: Incoming Damage moved to the left of the block indicator.
            settings.Widgets.Remove("incoming-damage");
        }
        if (settings.LayoutVersion < 4)
        {
            // 0.6.0: the counter tray attaches to the right of the HP bar; Ethereal default 0.7 → 0.8.
            settings.Widgets.Remove("relic-counters");
            if (Math.Abs(settings.EtherealOpacity - 0.7f) < 0.001f) settings.EtherealOpacity = 0.8f;
        }
        settings.LayoutVersion = QolSettings.CurrentLayoutVersion;
    }

    /// <summary>0.19.0: the one-off tab switches became entries in Tabs.</summary>
    private static void MigrateTabs(QolSettings settings)
    {
        if (settings.ShowDoublePlay == false) settings.Tabs["double-play:*"] = false;
        settings.ShowDoublePlay = null;
        settings.DimBlockedCards = null;
        settings.ShowInnateEternalBadges = null; // Innate/Eternal tabs were removed
        settings.Tabs.Remove("blocked"); // 0.23.1: the game's crossed-out cost already marks these cards
    }

    /// <summary>
    /// 0.23.0 (settings menu): Relics now only controls the tracker tray (relic tabs are
    /// Tabs "proc:Relic"), and turn timers became per-relic tracker entries (off by default).
    /// </summary>
    private static void MigrateSettings(QolSettings settings, bool hadSettings)
    {
        if (settings.SettingsVersion < 1)
        {
            foreach (var (relic, on) in settings.Relics.ToList())
            {
                // Relics also held countdown powers (tray only); only relic tabs were hidden by it.
                if (!on && !relic.EndsWith("Power", StringComparison.Ordinal)) settings.Tabs["proc:" + relic] = false;
            }
            if (settings.ShowTurnTimers == true)
            {
                foreach (var spec in Data.RelicSpecs.All.Where(relicCounterSpec => relicCounterSpec.TurnTimer)) settings.Relics.TryAdd(spec.TypeName, true);
            }
        }
        if (settings.SettingsVersion < 2)
        {
            // 0.43.0: a Run Reminders relic has a switch per place (card rewards, events, shops) instead of one.
            foreach (var (key, on) in settings.Tabs.Where(entry => entry.Key.StartsWith("reminder:", StringComparison.Ordinal)).ToList())
            {
                settings.Tabs.Remove(key);
                if (on) continue;
                if (key == "reminder:*") { settings.Features[QolSettings.RetiredRunReminders] = false; continue; }
                foreach (var place in Enum.GetValues<Data.ReminderPlace>())
                    settings.Tabs[Data.ChoiceReminders.Key(place, key["reminder:".Length..])] = false;
            }
        }
        // 1.26.0: the first-run setup. A file from before it is a player who has set the mod up already.
        if (settings.SettingsVersion < 3 && hadSettings) settings.SetupDone = true;
        // The tabs that would be on every card start off (decision #153). A file from before saved them on as it first met them,
        // not by a choice, so they go off there too.
        if (settings.SettingsVersion < 4)
            foreach (var key in Menu.SettingsCatalog.TabsOffByDefault) settings.Tabs[key] = false;
        // 2.0.0 (decision #185): each reminder place is a feature of its own; a place's group switch off becomes its relics' switches off.
        if (settings.SettingsVersion < 5)
            settings.FoldReminderPlaceSwitches(place => Menu.SettingsCatalog.Sources.Where(source => source.Reminder(place) != null).Select(source => source.Type));
        settings.ShowTurnTimers = null;
        settings.SettingsVersion = QolSettings.CurrentSettingsVersion;
    }

    private static Key ParseKey(string? name, Key fallback)
        => SpireQoL.Sim.EnumNames.TryParse<Key>(name, out var key, ignoreCase: true) ? key : fallback;
}
