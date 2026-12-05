using FileScape.Core.Interaction;
using FileScape.Core.Shell;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// PLANET-87 (AD-76): the selection card's actions for every kind of target in every view — a label shows a shortcut
/// only where the key does the same, a disabled action says why, and the hub is never handed to Windows as a path.
/// </summary>
public class SelectionActionsTests
{
    private static CardTargetInfo T(CardTarget kind, bool live = true, bool top = false, bool standing = false, bool inView = true) =>
        new(kind, kind == CardTarget.Hub ? "This computer" : "Item", live, top || kind == CardTarget.Hub, standing, inView);

    private static readonly CardView[] Views = [CardView.Map, CardView.Places, CardView.PlanetSurface, CardView.PlanetOverview];
    private static readonly CardTarget[] Kinds = [CardTarget.File, CardTarget.Folder, CardTarget.Link, CardTarget.LocationRoot, CardTarget.Hub];

    [Fact]
    public void Every_disabled_action_says_why_and_every_label_shows_only_its_own_views_keys()
    {
        foreach (var view in Views)
        foreach (var kind in Kinds)
        foreach (var live in new[] { true, false })
        foreach (var inView in new[] { true, false })
        {
            var a = SelectionActions.For(view, T(kind, live, inView: inView));
            foreach (var act in new[] { a.Open, a.Reveal, a.Parent, a.Fly, a.Copy })
            {
                if (!act.Enabled) { act.Tooltip.Should().StartWith(SelectionActions.Unavailable); act.Tooltip.Length.Should().BeGreaterThan(SelectionActions.Unavailable.Length + 10, "a reason follows"); }
                act.Tooltip.Should().NotBeNullOrWhiteSpace();
            }

            // Esc selects the parent only on a map; Enter opens everywhere except the overview, where it lands.
            a.Parent.Label.Contains("(Esc)").Should().Be(view == CardView.Map);
            a.Open.Label.Contains("(Enter)").Should().Be(view != CardView.PlanetOverview);
        }
    }

    [Fact]
    public void The_hub_opens_This_PC_and_offers_nothing_that_needs_a_path()
    {
        foreach (var view in Views)
        {
            var a = SelectionActions.For(view, T(CardTarget.Hub));
            a.Open.Enabled.Should().BeTrue();
            a.Open.Tooltip.Should().Contain("This PC");
            a.Reveal.Enabled.Should().BeFalse();
            a.Copy.Enabled.Should().BeFalse();
            a.Parent.Enabled.Should().BeFalse();
        }

        SelectionActions.ThisPcShellPath.Should().Be("shell:MyComputerFolder");
    }

    [Fact]
    public void On_a_planet_F_faces_what_is_on_this_world_and_says_why_not_otherwise()
    {
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.File)).Fly.Should().Be(new CardAction(true, "Face it (F)", "Turn to face it on this world or in its sky; F again turns back."));
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Folder, standing: true)).Fly.Tooltip.Should().Contain("standing on");
        var far = SelectionActions.For(CardView.PlanetSurface, T(CardTarget.LocationRoot, inView: false)).Fly;
        far.Enabled.Should().BeFalse();
        far.Tooltip.Should().Contain("Go inside (G)");
        SelectionActions.For(CardView.PlanetOverview, T(CardTarget.Folder)).Fly.Label.Should().Be("Zoom to (F)");
        SelectionActions.For(CardView.PlanetOverview, T(CardTarget.Folder, inView: false)).Fly.Enabled.Should().BeFalse();
        SelectionActions.For(CardView.Map, T(CardTarget.File, inView: false)).Fly.Should().Be(new CardAction(true, "Fly to (F)", "Bring the selection into view."));
    }

    [Fact]
    public void Show_in_Explorer_needs_real_files_and_Parent_needs_something_above()
    {
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.File, live: false)).Reveal.Enabled.Should().BeFalse();
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.File)).Reveal.Enabled.Should().BeTrue();
        SelectionActions.For(CardView.Map, T(CardTarget.Folder, top: true)).Parent.Should().Be(new CardAction(false, "Parent (Esc)", "Unavailable: Item is the top: nothing contains it."));
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.LocationRoot)).Parent.Enabled.Should().BeTrue("a drive's parent is the hub");
    }

    // Milestone C (C4): the card fitted to the platform's shell.

    [Fact]
    public void With_windows_capabilities_the_card_is_exactly_as_before()
    {
        foreach (var view in Views)
        foreach (var kind in Kinds)
        foreach (var live in new[] { true, false })
        {
            SelectionActions.For(view, T(kind, live), ShellCapabilities.Windows).Should().Be(SelectionActions.For(view, T(kind, live)));
        }
    }

    [Fact]
    public void Without_a_shell_adapter_open_and_show_in_folder_are_off_on_live_data_and_say_why()
    {
        foreach (var view in Views)
        foreach (var kind in Kinds)
        {
            var a = SelectionActions.For(view, T(kind), ShellCapabilities.None);
            var plain = SelectionActions.For(view, T(kind));
            foreach (var (act, was) in new[] { (a.Open, plain.Open), (a.Reveal, plain.Reveal) })
            {
                act.Enabled.Should().BeFalse();
                act.Label.Should().Be(was.Label);
                act.Tooltip.Should().StartWith(SelectionActions.Unavailable + "not available here");
            }

            (a.Parent, a.Fly, a.Copy).Should().Be((plain.Parent, plain.Fly, plain.Copy));
        }
    }

    [Fact]
    public void Synthetic_data_keeps_its_actions_whatever_the_shell()
    {
        foreach (var view in Views)
        foreach (var kind in Kinds)
        {
            SelectionActions.For(view, T(kind, live: false), ShellCapabilities.None).Should().Be(SelectionActions.For(view, T(kind, live: false)));
        }
    }

    [Fact]
    public void Tooltips_name_the_platforms_file_manager()
    {
        var files = new ShellCapabilities(true, true, true, true, "Files");
        var a = SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Folder), files);
        var plain = SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Folder));
        plain.Open.Tooltip.Should().Contain("File Explorer", "the Windows text names it");
        a.Open.Tooltip.Should().Be(plain.Open.Tooltip.Replace("File Explorer", "Files"));
        a.Reveal.Tooltip.Should().NotContain("File Explorer");
    }

    // PD-6: what a non-Windows shell does not promise.

    [Fact]
    public void Windows_supplies_its_computer_view_and_the_hub_opens_it()
    {
        ShellCapabilities.Windows.ComputerView.Should().Be("shell:MyComputerFolder");
        ShellCapabilities.None.ComputerView.Should().BeNull();
        foreach (var view in Views)
            SelectionActions.For(view, T(CardTarget.Hub), ShellCapabilities.Windows).Open.Enabled.Should().BeTrue();
    }

    [Fact]
    public void A_shell_without_a_computer_view_has_the_hubs_open_off_and_says_why()
    {
        var files = new ShellCapabilities(true, true, true, true, "Files"); // can open, but no "This PC"
        foreach (var view in Views)
        {
            var a = SelectionActions.For(view, T(CardTarget.Hub), files);
            var plain = SelectionActions.For(view, T(CardTarget.Hub));
            a.Open.Enabled.Should().BeFalse();
            a.Open.Label.Should().Be(plain.Open.Label);
            a.Open.Tooltip.Should().StartWith(SelectionActions.Unavailable + "not available here");
            SelectionActions.For(view, T(CardTarget.Folder), files).Open.Enabled.Should().BeTrue("only the hub needs the computer view");
            SelectionActions.For(view, T(CardTarget.Hub, live: false), files).Should().Be(SelectionActions.For(view, T(CardTarget.Hub, live: false)), "synthetic data keeps its actions");
        }
    }

    [Fact]
    public void A_reveal_that_does_not_select_the_item_does_not_promise_it()
    {
        var opensFolderOnly = new ShellCapabilities(true, true, RevealSelectsItem: false, true, "Files");
        foreach (var kind in new[] { CardTarget.File, CardTarget.Folder, CardTarget.Link, CardTarget.LocationRoot })
        {
            var t = T(kind) with { Location = Model.LocationKind.Drive };
            var selects = SelectionActions.For(CardView.PlanetSurface, t, ShellCapabilities.Windows).Reveal;
            var not = SelectionActions.For(CardView.PlanetSurface, t, opensFolderOnly).Reveal;
            selects.Tooltip.Should().Contain("selected", kind.ToString());
            not.Enabled.Should().Be(selects.Enabled);
            not.Label.Should().Be(selects.Label);
            not.Tooltip.Should().Contain("Files").And.Contain("not selected", kind.ToString());
            not.Tooltip.Should().NotContain("with Item selected").And.NotContain("itself selected");
        }

        var link = SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Link), opensFolderOnly).Reveal.Tooltip;
        link.Should().Contain("not its target's");
    }

    /// <summary>AD-107 (LSKY-18): a far world drawn in the surface sky can be faced; one that is not says why, naming the far sky's reasons.</summary>
    [Fact]
    public void Face_on_the_surface_follows_what_is_drawn_in_the_sky_and_says_why_not()
    {
        SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Folder, inView: true)).Fly.Enabled.Should().BeTrue("a far world drawn and not hidden can be faced");
        var off = SelectionActions.For(CardView.PlanetSurface, T(CardTarget.Folder, inView: false)).Fly;
        off.Enabled.Should().BeFalse();
        off.Tooltip.Should().Contain("drawn in its sky").And.Contain("behind a world").And.Contain("Go inside (G)");
    }
}
