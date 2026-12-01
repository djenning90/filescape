using FileScape.App.Planets;
using FileScape.App.Ui;
using FileScape.Core.Model;
using FileScape.Core.Places;
using FileScape.Core.Shell;
using Godot;

namespace FileScape.App;

/// <summary>
/// The reading view's session side (PLANET-52/53, AD-62): reading a file into the HUD's reading view (bounded, off the
/// main thread, Markdown rendered with usable links), following a clicked link, and Open with Windows from the reader.
/// A link is followed only because it was clicked: an anchor scrolls (the HUD does that itself), a relative path is
/// checked on disk then read here (a text file), gone to (a folder, or another file's folder with it selected), or said
/// to be missing; http, https and mailto go to the browser or mail program through the shell (recorded, not launched,
/// under <c>--test-shell=record</c>); anything else is refused with the reason. Images are never loaded, remote or local.
/// Open and web links follow the shell's capabilities (PD-2, <see cref="ReaderActions"/>): where the shell cannot open
/// (live data, no adapter) they are "not available here" before anything is asked, shown as ReportShell shows it
/// (<see cref="ShellOutcome"/>: neutral, never the failure colour).
/// Preserve: nothing here runs on its own — every read and every launch follows a deliberate key or click — and every
/// outcome is said in the reader's status line and as a toast drawn above the reader.
/// </summary>
public partial class Main
{
    /// <summary>The largest file a link opens in the reader rather than going to its folder, bytes (the preview's text limit; rationale not recorded beyond that).</summary>
    private const long ReaderLinkMaxBytes = 4L * 1024 * 1024;

    /// <summary>Folders climbed from a document to find its repository root for a link written with a leading '/' (a deep
    /// docs tree is rarely deeper; each step is one existence check, on a click).</summary>
    private const int ProjectRootSearchDepth = 12;

    /// <summary>The data the session's shell acts on is live (real files), as of the last StartScan: the reader's rules use it.</summary>
    private bool _readerLive;

    /// <summary>Called once the HUD exists: the reader's link clicks and its Open button.</summary>
    private void ConnectReader()
    {
        _hud.ReaderLinkClicked += FollowReaderLink;
        _hud.ReaderOpenRequested += OpenFromReader;
    }

    /// <summary>
    /// Reads <paramref name="path"/> (bounded: <see cref="Readme.MaxBytes"/>, <see cref="Readme.MaxLines"/>) on a worker
    /// and shows it in the reading view, at the heading <paramref name="anchor"/> if given. Markdown is rendered with usable
    /// links; anything else is plain text. A file cut at a limit says so at its end and in the footer.
    /// </summary>
    public void ShowDocument(string path, string title, string? anchor = null)
    {
        var markdown = PlanetWorld.IsMarkdown(path);
        Task.Run(() => Readme.Read(path)).ContinueWith(t => Callable.From(() =>
        {
            var r = t.Result;
            LastReadme = r;
            GD.Print($"[reader] {path}: {r.Text.Length} chars, {(markdown ? "markdown" : "plain")}, truncated={r.Truncated}, error={r.Error ?? "-"}");
            ReleaseAllInput();
            if (r.Error != null)
            {
                _hud.ShowReader(new ReaderDocument(title, ReaderText.ErrorBody(r.Error), "Nothing was shown.", path));
                return;
            }

            var doc = markdown ? MarkdownText.Render(r.Text) : new MarkdownDocument(MarkdownText.PlainToBbcode(r.Text), [], new Dictionary<string, int>());
            var body = doc.Bbcode;
            if (r.Truncated)
            {
                // PLANET-52: a genuine limit is said where the reading stops, not only in the footer.
                body += ReaderText.CutNote;
            }

            var footer = ReaderText.Footer(markdown, r.Truncated);
            _hud.ShowReader(new ReaderDocument(title, body, footer, path, doc.Links, doc.Anchors), anchor);
            ReaderViews++;
        }).CallDeferred());
    }

    /// <summary>Documents shown in the reading view this session (probes).</summary>
    public int ReaderViews { get; private set; }

    /// <summary>A title for a document: its folder's name and its own.</summary>
    private static string DocumentTitle(string path)
    {
        var trimmed = path.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        var name = trimmed[(cut + 1)..];
        var folder = cut > 0 ? trimmed[..cut].TrimEnd('\\', '/') : "";
        var fcut = folder.LastIndexOfAny(['\\', '/']);
        return (fcut >= 0 ? folder[(fcut + 1)..] + " · " : "") + name;
    }

    /// <summary>The folder above <paramref name="documentPath"/> that holds a .git (GitHub's root for a link starting '/'), or null.</summary>
    private static string? ProjectRootOf(string documentPath)
    {
        var dir = System.IO.Path.GetDirectoryName(documentPath);
        for (var i = 0; i < ProjectRootSearchDepth && !string.IsNullOrEmpty(dir); i++, dir = System.IO.Path.GetDirectoryName(dir))
        {
            if (System.IO.Directory.Exists(System.IO.Path.Combine(dir, ".git")) || System.IO.File.Exists(System.IO.Path.Combine(dir, ".git"))) return dir;
        }

        return null;
    }

    /// <summary>The links followed this session, newest last (probes): "kind address".</summary>
    public readonly List<string> FollowedLinks = [];

    /// <summary>A link clicked in the reading view (anchors are the HUD's): see the class summary.</summary>
    private void FollowReaderLink(ReaderDocument doc, MarkdownLink link)
    {
        if (doc.Path == null) return;
        var target = MarkdownLinks.Resolve(link.Target, doc.Path, link.Target.TrimStart().StartsWith('/') ? ProjectRootOf(doc.Path) : null);
        FollowedLinks.Add($"{target.Kind} {target.Address}{(target.Fragment is { Length: > 0 } f ? "#" + f : "")}");
        GD.Print($"[reader] link “{link.Text}” → {target.Kind} {target.Address} #{target.Fragment}");
        switch (target.Kind)
        {
            case MarkdownLinkKind.Anchor:
                _hud.JumpToAnchor(target.Fragment ?? "");
                return;
            case MarkdownLinkKind.Refused:
                ReaderSays($"Not followed: {link.Target} ({target.Reason}).", bad: true);
                return;
            case MarkdownLinkKind.Web:
            {
                // PD-2: refused before the shell is asked where it cannot open (a recorder would record it as done).
                var r = ReaderActions.Refuse(_readerLive, _shell.Capabilities) ?? _shell.Open(target.Address);
                LastShellMessage = r.Message;
                LastShellResult = r;
                var report = ShellOutcome.Of(r);
                ReaderSays(r.Succeeded ? $"{MarkdownLinks.Describe(target)} ({r.Message})" : report.Text, report.Tone);
                return;
            }
        }

        // A local file or folder: checked now, on the click.
        var path = target.Address;
        try
        {
            if (System.IO.Directory.Exists(path))
            {
                _hud.HideReadme();
                _hud.Toast($"Going to {DocumentTitle(path)}…");
                OnPathSubmitted(path);
                return;
            }

            if (System.IO.File.Exists(path))
            {
                var size = new System.IO.FileInfo(path).Length;
                if (PlanetText.LooksLikeText(System.IO.Path.GetFileName(path)) && size <= ReaderLinkMaxBytes)
                {
                    ShowDocument(path, DocumentTitle(path), target.Fragment);
                    return;
                }

                _hud.HideReadme();
                _hud.Toast($"Going to {DocumentTitle(path)} (it is not text to read here: Enter there opens it with Windows)…");
                OnPathSubmitted(path); // a file: its folder, with it selected
                return;
            }
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ReaderSays($"Could not reach {link.Target}: {e.Message}", bad: true);
            return;
        }

        ReaderSays($"Not found: {link.Target} (looked for {path}).", bad: true);
    }

    /// <summary>The outcome of something done in the reader: its status line, and a toast drawn above it.</summary>
    private void ReaderSays(string text, bool bad) => ReaderSays(text, bad ? ShellTone.Failed : ShellTone.Succeeded);

    /// <summary>
    /// As above, by tone (<see cref="ShellOutcome"/>): a failure in the failure colour; an unsupported action in the neutral
    /// colour ReportShell uses, as long as a failure; anything else (a success, or the mock's description) as a success,
    /// as the reader always showed it.
    /// </summary>
    private void ReaderSays(string text, ShellTone tone)
    {
        var bad = tone == ShellTone.Failed;
        var color = bad ? new Color(1f, 0.5f, 0.45f) : tone == ShellTone.Unsupported ? UnsupportedToastColor : new Color(0.6f, 1f, 0.7f);
        _hud.SetReaderStatus(text, bad, sticky: true);
        _hud.Toast(text, color, tone is ShellTone.Failed or ShellTone.Unsupported ? ShellFailureToastSeconds : 6);
    }

    /// <summary>
    /// Open with Windows from the reader (its button, or Enter while reading). First, where the shell cannot open, it is
    /// "not available here" and nothing is asked (PD-2). The file being read is the selection when it came from the world,
    /// so the usual Open runs (with its confirmations); a file reached through a link is opened by its path, after the
    /// same check for files that run code (<see cref="ReaderActions.DecideOpen"/>).
    /// </summary>
    private void OpenFromReader(string path)
    {
        var isSelection = _tree != null && _selection.Selected >= 0 && string.Equals(_tree.FullPath(_selection.Selected), path, StringComparison.OrdinalIgnoreCase);
        var d = ReaderActions.DecideOpen(path, isSelection, _readerLive, _shell.Capabilities);
        switch (d.Step)
        {
            case ReaderOpenStep.Unsupported:
                ReportShell(d.Refusal!);
                break;
            case ReaderOpenStep.OpenSelection:
                RequestOpen();
                break;
            case ReaderOpenStep.Confirm:
                Confirm(d.Question!, () => ReportShell(_shell.Open(path)));
                return;
            default:
                ReportShell(_shell.Open(path));
                break;
        }

        if (ConfirmShowing) _hud.SetReaderStatus("Asking first: see the question above.", bad: false, sticky: true);
        else if (LastShellResult is { } r && ShellOutcome.Of(r) is var report) _hud.SetReaderStatus(report.Text, bad: report.Tone == ShellTone.Failed, sticky: true);
    }

    /// <summary>
    /// Keys while the reading view is open (PLANET-52), before any shortcut: Enter opens the file with Windows, R or Esc
    /// closes it (R from the planets' preview expands, so R again collapses), the arrows and Page keys scroll it (its text
    /// takes the keyboard back if a click elsewhere took it), and no other key reaches the game. F keys and Ctrl chords pass.
    /// </summary>
    private bool ReaderKey(InputEvent e)
    {
        if (!_hud.ReadmeVisible || e is not InputEventKey { Pressed: true } k) return false;
        if (k.CtrlPressed || k.AltPressed || k.MetaPressed || k.Keycode is >= Key.F1 and <= Key.F12 || k.Keycode == Key.Escape) return false;
        if (k.Echo && k.Keycode is not (Key.Up or Key.Down or Key.Pageup or Key.Pagedown)) return true;
        switch (k.Keycode)
        {
            case Key.Enter or Key.KpEnter:
                _hud.RequestReaderOpen();
                return true;
        }

        if (k.IsAction(InputBindings.Readme))
        {
            _hud.HideReadme();
            return true;
        }

        _hud.FocusReader(); // the next arrow scrolls it
        return true;
    }
}
