using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Debug;
using Sts2Mods.Core.Features;
using Sts2Mods.Core.Game;
using Sts2Mods.Core.Ui;

namespace SpireQoL.Features;

/// <summary>
/// "Spire QoL: N versions behind" just above the game's "MODDED (n)" note on the main menu, when newer
/// releases are on GitHub, or "Spire QoL up to date!" when GitHub says there are none. A test build (its
/// version isn't a release, or it was built with uncommitted changes) shows its version, commit and the
/// newest release instead. Checked once each time the main menu appears (off the main thread), never
/// during a run. Clicking it opens the releases page. To its right, the game's settings gear opens the Spire QoL settings menu
/// (shown even before GitHub answers). Spec: docs/FEATURES.md#update-notice.
/// </summary>
public sealed class UpdateNoticeFeature : IFeature, IFrameFeature
{
    internal const string Repo = "Jazzer360/sts2-mods";
    private const string TagPrefix = "spireqol-v";

    private static readonly Color Behind = new(0.62f, 0.85f, 0.62f);
    private static readonly Color UpToDate = new(0.75f, 0.75f, 0.72f, 0.8f);
    private static readonly Color TestBuild = new(0.95f, 0.7f, 0.45f);
    private static readonly Color Checking = new(0.75f, 0.75f, 0.72f, 0.55f);
    private static readonly Color GearDimmed = new(0.85f, 0.85f, 0.85f, 0.85f);

    private bool _onMenu;
    private Task<GitHubReleases.Status?>? _check;
    private GitHubReleases.Status? _status; // null: GitHub hasn't answered (nothing shown)
    /// <summary>The notice's text for <see cref="_status"/>, built once when GitHub answers (decision #177: a steady frame builds no string).</summary>
    private string? _statusText;
    /// <summary>What the label was last given: it's set again only when that changes, so a frame on the menu allocates nothing.</summary>
    private string? _shownText;
    private Color? _shownColor;
    private const string CheckingText = "Checking for Spire QoL updates…";
    private Label? _label;
    private Control? _warning;
    private int _searchCooldown;
    private bool _loggedMissing, _logged;

    public string Id => "update-notice";
    public string DisplayName => "Update Notice";
    public bool EnabledByDefault => true;

    public void Apply(Harmony harmony)
    {
        // Frame-driven; no patches.
    }

    public void Attach(OverlayHost host)
    {
    }

    public void OnFrame(OverlayHost host)
    {
        var menu = NGame.Instance?.MainMenu;
        // Not once a run has begun: the menu stays in the tree while the run loads (the character select's Embark), and the notice placed
        // there on every frame of it made garbage on frames where nothing changed (decision #177; a dev review's steady lines, 2026-12-04).
        var onMenu = menu != null && GodotObject.IsInstanceValid(menu) && menu.IsVisibleInTree()
                     && MegaCrit.Sts2.Core.Runs.RunManager.Instance is not { IsInProgress: true };
        if (onMenu && !_onMenu)
        {
            // Arrived at the main menu: ask once for this visit.
            var current = typeof(ModEntry).Assembly.GetName().Version ?? new Version(0, 0, 0);
            _check = Task.Run(() => GitHubReleases.Check(Repo, TagPrefix, current, ModEntry.Id));
            _searchCooldown = 0;
            _loggedMissing = false;
        }
        _onMenu = onMenu;
        if (!onMenu) return;

        if (_check is { IsCompleted: true } done)
        {
            _check = null;
            var status = done.Status == TaskStatus.RanToCompletion ? done.Result : null;
            if (status != null)
            {
                _status = status;
                _statusText = Text(status);
                ModEntry.Log.Detail($"update notice: {_statusText}");
            }
        }
        Show(menu!);
    }

    /// <summary>Opens the settings menu (set by ModEntry once the menu exists): the gear beside the notice.</summary>
    public Action? OpenSettings { get; set; }

    private TextureRect? _gear;
    private int _fontSize = 18;
    private const string GearPath = "res://images/packed/common_ui/top_bar/top_bar_settings.png";

    private void Show(Node menu)
    {
        if (!EnsureNodes(menu)) return;
        var label = _label!;
        var gear = _gear!;
        var warning = _warning!;

        // While GitHub hasn't answered (the first visit to the menu), say so, so the notice doesn't seem to be missing.
        // Each property is set only when it changes: a node given a new size or place tells the game's listeners, which can allocate.
        var labelVisible = _status != null || _check != null;
        if (label.Visible != labelVisible) label.Visible = labelVisible;
        var (text, color) = _status is { } status ? (_statusText, IsTestBuild(status) ? TestBuild : status.Newer > 0 ? Behind : UpToDate)
            : _check != null ? (CheckingText, Checking) : ((string?)null, default(Color));
        if (text != null && !ReferenceEquals(text, _shownText))
        {
            label.Text = text;
            _shownText = text;
        }
        if (text != null && color != _shownColor)
        {
            label.AddThemeColorOverride(GodotNames.Name("font_color"), color);
            _shownColor = color;
        }
        var gearVisible = OpenSettings != null && Cards.GameIcons.Valid(gear.Texture);
        if (gear.Visible != gearVisible) gear.Visible = gearVisible;
        var modulate = gear.GetGlobalRect().HasPoint(gear.GetGlobalMousePosition()) ? Colors.White : GearDimmed;
        if (gear.Modulate != modulate) gear.Modulate = modulate;

        // Just above the game's label, on the same side of the screen (it sits in a corner; beside it could run off the
        // edge), with the gear to the right of the notice (or alone while GitHub hasn't answered).
        var min = label.Visible ? label.GetMinimumSize() : Vector2.Zero;
        if (label.Size != min) label.Size = min;
        var gearSize = gear.Visible ? Math.Max(24f, _fontSize * 1.6f) : 0f;
        if (gear.Size != new Vector2(gearSize, gearSize)) gear.Size = new Vector2(gearSize, gearSize);
        const float gap = 8;
        var height = Math.Max(min.Y, gearSize);
        var width = min.X + (label.Visible && gear.Visible ? gap : 0) + gearSize;
        var screen = warning.GetViewportRect().Size;
        var rect = warning.GetGlobalRect();
        var rightSide = rect.GetCenter().X > screen.X / 2;
        var left = rightSide ? warning.Size.X - width : 0;
        var top = -height - 2;
        var labelPosition = new Vector2(left, top + (height - min.Y) / 2);
        if (label.Position != labelPosition) label.Position = labelPosition;
        var gearPosition = new Vector2(left + width - gearSize, top + (height - gearSize) / 2);
        if (gear.Position != gearPosition) gear.Position = gearPosition;
        if (!_logged)
        {
            _logged = true;
            ModEntry.Log.Detail($"update notice: shown at {label.GetGlobalRect()}, gear at {gear.GetGlobalRect()}, above {warning.GetPath()} at {rect} (screen {screen})");
        }
    }

    /// <summary>Finds the game's MODDED label and adds the notice and the gear to it (it can appear a few frames after the menu).</summary>
    private bool EnsureNodes(Node menu)
    {
        if (_label != null && GodotObject.IsInstanceValid(_label) && _gear != null && GodotObject.IsInstanceValid(_gear)
            && _warning != null && GodotObject.IsInstanceValid(_warning)) return true;
        if (_searchCooldown-- > 0) return false;
        _searchCooldown = 30;
        _warning = ModdedWarning(menu);
        if (_warning == null)
        {
            if (!_loggedMissing) ModEntry.Log.Warn("update notice: the main menu's MODDED label wasn't found yet");
            _loggedMissing = true;
            return false;
        }
        var size = _warning.GetThemeFontSize(GodotNames.Name("font_size"));
        _fontSize = size > 0 ? size : 18;
        _label = UiKit.Label("", _fontSize, Behind);
        _shownText = null; // a new label: it's given its text and colour on this frame
        _shownColor = null;
        _label.HorizontalAlignment = HorizontalAlignment.Right;
        _label.MouseFilter = Control.MouseFilterEnum.Stop;
        _label.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _label.TooltipText = "Open Spire QoL's releases on GitHub (the newest one when you're behind)";
        _label.GuiInput += inputEvent =>
        {
            if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OS.ShellOpen(ReleasesLink(_status));
        };
        _warning.AddChild(_label);

        // The game's own gear (the in-run top bar's settings button art).
        _gear = UiKit.Icon(ResourceLoader.Exists(GearPath) ? ResourceLoader.Load<Texture2D>(GearPath) : null, size: 24);
        _gear.MouseFilter = Control.MouseFilterEnum.Stop;
        _gear.MouseDefaultCursorShape = Control.CursorShape.PointingHand;
        _gear.TooltipText = "Spire QoL settings";
        _gear.GuiInput += inputEvent =>
        {
            if (inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) OpenSettings?.Invoke();
        };
        _warning.AddChild(_gear);
        _logged = false;
        return true;
    }


    private static bool Dirty => BuildInfo.Dirty;

    /// <summary>The newest Spire QoL release when you're behind (its download), else Spire QoL's releases (not the repo's other mods').</summary>
    internal static string ReleasesLink(GitHubReleases.Status? status) =>
        status is { Newer: > 0, Latest: { } latest } ? GitHubReleases.ReleaseUrl(Repo, TagPrefix, latest) : GitHubReleases.PageUrl(Repo, TagPrefix);

    private static bool IsTestBuild(GitHubReleases.Status status) => !status.Released || Dirty || BuildInfo.Dev;

    private static string Text(GitHubReleases.Status status)
    {
        if (IsTestBuild(status))
        {
            var (version, built) = (BuildInfo.Version, BuildInfo.BuiltAt.ToString("MMM d HH:mm"));
            var lines = new List<string>
            {
                $"Spire QoL {version}{(BuildInfo.Dev ? "-dev" : "")}{(BuildInfo.Commit == "" ? "" : "+" + BuildInfo.Commit)} test build ({(Dirty ? "uncommitted changes, " : "")}built {built})",
                $"version {version} {(status.Released ? "is already released" : "isn't released yet")}; newest release {status.Latest?.ToString() ?? "none"}{(status.Newer > 0 ? $", {status.Newer} newer" : "")}",
            };
            return string.Join('\n', lines);
        }
        return status.Newer > 0 ? $"Spire QoL: {status.Newer} version{(status.Newer == 1 ? "" : "s")} behind (new version on GitHub)" : "Spire QoL up to date!";
    }

    /// <summary>The game's "MODDED (n)" label in the main menu's info corner (NDebugInfoLabelManager).</summary>
    private static Control? ModdedWarning(Node menu) => Find(menu) ?? (NGame.Instance is { } nGame ? Find(nGame) : null);

    // The visible one (the game keeps another for in-run screens).
    private static Control? Find(Node node)
    {
        if (node is NDebugInfoLabelManager && node.GetNodeOrNull<Control>(GodotNames.Path("%ModdedWarning")) is { } control && control.IsVisibleInTree()) return control;
        foreach (var otherNode in node.GetChildren())
            if (Find(otherNode) is { } found) return found;
        return null;
    }
}
