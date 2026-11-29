using FileScape.Core.Interaction;
using Godot;

namespace FileScape.App.Ui;

/// <summary>
/// The quick controls strip (PLANET-153's first-run hint, made restorable: A2, 2026-11-29): the compact line of key caps
/// at the bottom centre. It starts as the first-run hint and goes for good by the first-run rules (60 s, moving and
/// flying, opening Help, Settings or Destinations, Places' ascent chip); DJ asked to be able to bring the same strip back,
/// so Help has <b>Show quick controls</b> / <b>Hide quick controls</b> beside Learn to play, and the strip has a ×.
/// Full Help (F1) and the Key (K) stay separate features; there is no new key (H, F1 and K are taken), and Esc is not
/// the strip's: it is not a keyboard panel (Main.KeyboardOwner), so Esc keeps its layering.
/// <para>
/// States: <see cref="QuickControls.Off"/>, <see cref="QuickControls.FirstRun"/>, <see cref="QuickControls.OnDemand"/>.
/// An on-demand strip stays until its × or Hide; Help and the ascent chip only cover it while they are up. Per view: Planets
/// on foot show <see cref="PlanetsHintText"/>, Places <see cref="PlacesHintText"/>, the maps <see cref="HintText"/>. The
/// overview has its own first-run hint at the top (PlanetWorld.UniverseNav), so a first-run strip is hidden there; on
/// demand the strip shows the overview's controls instead (<see cref="Planets.PlanetWorld.UniverseHintMarkup"/>) and the
/// top hint steps aside (one copy of the same text). At the telescope the strip is hidden: the eyepiece's caption has
/// its own key line (the keys there differ: W / S zoom, A / D swing, Enter travels, Esc or E steps back), and the Planets
/// strip's "W A S D run" would be wrong (A4 review, 2026-11-29).
/// </para>
/// Preserve: every 2D item, so a clean capture never shows it (AD-100: the canvas cull mask); the panel ignores the mouse
/// and only the × takes clicks; it is in <see cref="BlockingRects"/> while shown.
/// </summary>
public partial class Hud
{
    /// <summary>Where the quick controls strip is in its life (A2).</summary>
    public enum QuickControls
    {
        /// <summary>Not shown (dismissed, or the first-run hint ran its course).</summary>
        Off,

        /// <summary>The first-run hint: goes by the first-run rules.</summary>
        FirstRun,

        /// <summary>Brought back from Help: stays until its × or Hide quick controls.</summary>
        OnDemand,
    }

    private QuickControls _quickControls = QuickControls.FirstRun;
    private Button _hintClose = null!;
    private Button _quickControlsButton = null!;

    /// <summary>The current view's strip text (SetExperience); the overview's replaces it while it is open.</summary>
    private string _viewHintMarkup = HintText;

    /// <summary>The overview is open (SetPlanetsOverview).</summary>
    private bool _overviewOpen;

    /// <summary>The telescope's eyepiece view is open (SetPlanetsTelescope): the strip steps aside for its caption's key line.</summary>
    private bool _telescopeOpen;

    /// <summary>The telescope's view opened or closed (PlanetWorld.Telescope).</summary>
    public void SetPlanetsTelescope(bool open) => _telescopeOpen = open;

    /// <summary>Space between the strip's text and its ×, viewport units.</summary>
    private const float QuickControlsCloseGap = 6f;

    public const string ShowQuickControlsText = "Show quick controls";
    public const string HideQuickControlsText = "Hide quick controls";
    private const string QuickControlsButtonTooltip = "The short strip of the main keys at the bottom of the view (the one shown at first). Its × hides it again.";

    /// <summary>The strip's state (probes).</summary>
    public QuickControls QuickControlsState => _quickControls;

    /// <summary>Brought back from Help (PlanetWorld: the overview's own hint steps aside).</summary>
    public bool QuickControlsOnDemand => _quickControls == QuickControls.OnDemand;

    /// <summary>The strip's and its ×'s rectangles, Help's button and its text (viewport units; probes click them).</summary>
    public Rect2 HintRect => _hintPanel.GetGlobalRect();
    public Rect2 HintCloseRect => _hintClose.GetGlobalRect();
    public Rect2 QuickControlsButtonRect => _quickControlsButton.GetGlobalRect();
    public string QuickControlsButtonText => _quickControlsButton.Text;

    /// <summary>Hides the strip for good (the ×; probes): Help brings it back.</summary>
    public void DismissHint()
    {
        _quickControls = QuickControls.Off;
        _hintPanel.Visible = false;
        UpdateQuickControlsButton();
    }

    /// <summary>A first-run rule fired (Help, Settings, Destinations, moved and flown, the timeout): only a first-run strip goes.</summary>
    private void EndFirstRunHint()
    {
        if (_quickControls == QuickControls.FirstRun) DismissHint();
    }

    /// <summary>Help's Show / Hide quick controls: closes Help, so the strip (or its absence) is what one sees next.</summary>
    private void ToggleQuickControlsFromHelp()
    {
        _quickControls = _quickControls == QuickControls.Off ? QuickControls.OnDemand : QuickControls.Off;
        _help.Visible = false;
        UpdateQuickControls(NowSeconds);
        UpdateQuickControlsButton();
    }

    private void UpdateQuickControlsButton() =>
        _quickControlsButton.Text = _quickControls == QuickControls.Off ? ShowQuickControlsText : HideQuickControlsText;

    /// <summary>Every frame (Hud._Process, before the strip is placed): the first-run rules, the text for the view, and visibility.</summary>
    private void UpdateQuickControls(double nowS)
    {
        if (_quickControls == QuickControls.FirstRun && (nowS - _hintShownAt > HintTimeoutSeconds || _ascentPanel.Visible)) DismissHint(); // the ascent chip: one bottom line at a time

        var overview = _planetsMode && _overviewOpen;
        var telescope = _planetsMode && _telescopeOpen;
        var markup = overview ? Planets.PlanetWorld.UniverseHintMarkup : _viewHintMarkup;
        if (markup != _hintMarkup) SetHintMarkup(markup);
        _hintPanel.Visible = _quickControls switch
        {
            QuickControls.FirstRun => !_help.Visible && !overview && !telescope, // the overview teaches with its own first-run hint
            QuickControls.OnDemand => !_help.Visible && !_ascentPanel.Visible && !telescope,
            _ => false,
        };
    }
}
