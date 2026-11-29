using FileScape.Core.Interaction;

namespace FileScape.Core.Tests;

/// <summary>
/// A2 (2026-11-29): Help says how to bring the quick controls strip back (its Show quick controls button) and how to hide
/// it (the strip's ×), and names the screenshot key; the strip itself is the HUD's (app), checked by planets-screenshot.
/// </summary>
public class HelpSheetQuickControlsTests
{
    [Fact]
    public void Help_names_the_quick_controls_action_and_its_dismissal()
    {
        var plain = UiText.Plain(HelpSheet.Planets);
        plain.Should().Contain("Show quick controls").And.Contain("×");
        plain.Should().Contain("Learn to play", "the two actions above the sheet are named together");
        UiText.Keys(HelpSheet.Markup).Should().Contain("F12");
    }
}
