using FileScape.Core.Model;

namespace FileScape.Core.Interaction;

/// <summary>
/// Enough of a folder's path to tell it apart (AD-107, LSKY-16; design 2.7.2): the detail line of a far body's name in the
/// surface sky, where many folders share a name ("src", "docs", "Notes") and the sky shows them side by side. It exists so a
/// hover identifies where a world leads without a full path on every label, and the selection card can show the whole path
/// in a line that fits (<see cref="MiddleEllipsis"/>).
/// <para>
/// <see cref="Distinguishing"/> returns the shortest suffix of ancestor names (nearest first in the search, written
/// root-to-leaf) that no other folder of the same display name in <c>sameNamed</c> shares, from 1 up to
/// <c>maxNames</c> names; at least the parent's name is always shown. A suffix longer than <c>maxChars</c> keeps its
/// right end behind a leading "…". The separator is the one the tree's paths use ('\' for Windows locations, '/' otherwise).
/// </para>
/// <para>
/// What a change must preserve: pure and deterministic; names are compared exactly (ordinal), so two folders the tree keeps
/// apart are told apart; the folder's own name is never part of the context (the label already shows it); the root has no
/// context (an empty string).
/// </para>
/// </summary>
public static class PathContext
{
    /// <summary>The ellipsis a shortened path or name carries where text was left out.</summary>
    public const string Ellipsis = "…";

    /// <summary>
    /// The shortest ancestor suffix of <paramref name="id"/> that differs from that of every other folder in
    /// <paramref name="sameNamed"/> with the same display name (others are ignored), within <paramref name="maxNames"/> names
    /// and <paramref name="maxChars"/> characters. Empty for the root.
    /// </summary>
    public static string Distinguishing(FsTree tree, int id, IEnumerable<int> sameNamed, int maxNames = 3, int maxChars = 48)
    {
        if (!tree.Contains(id)) return "";
        var mine = Ancestors(tree, id, maxNames);
        if (mine.Count == 0) return "";
        var name = tree.DisplayName(id);
        var rivals = sameNamed
            .Where(o => o != id && tree.Contains(o) && string.Equals(tree.DisplayName(o), name, StringComparison.Ordinal))
            .Distinct()
            .Select(o => Ancestors(tree, o, maxNames))
            .ToList();
        var take = 1;
        for (; take < mine.Count; take++)
        {
            var k = take;
            if (rivals.All(r => !SameSuffix(mine, r, k))) break;
        }

        var separator = Separator(tree, id);
        var parts = mine.Take(take).Reverse();
        return FitLeft(string.Join(separator, parts), maxChars);
    }

    /// <summary>
    /// <paramref name="text"/> shortened to at most <paramref name="maxChars"/> characters by leaving out its middle (a path's
    /// start and its last names both stay readable); unchanged when it fits.
    /// </summary>
    public static string MiddleEllipsis(string text, int maxChars)
    {
        if (text.Length <= maxChars || maxChars < 3) return text;
        var keep = maxChars - Ellipsis.Length;
        var head = keep / 2;
        var tail = keep - head;
        return text[..head] + Ellipsis + text[^tail..];
    }

    /// <summary>Keeps the right end of <paramref name="text"/> behind a leading "…" when it is longer than <paramref name="maxChars"/>.</summary>
    private static string FitLeft(string text, int maxChars) =>
        text.Length <= maxChars || maxChars <= Ellipsis.Length ? text : Ellipsis + text[^(maxChars - Ellipsis.Length)..];

    /// <summary>Up to <paramref name="max"/> ancestor display names of <paramref name="id"/>, nearest first, trailing separators trimmed (a drive root's "C:\" is "C:").</summary>
    private static List<string> Ancestors(FsTree tree, int id, int max)
    {
        var list = new List<string>(max);
        foreach (var a in tree.Ancestors(id))
        {
            if (list.Count >= max) break;
            if (tree[a].IsHub) break; // "This computer" is FileScape's hub, not part of any path
            var n = tree.DisplayName(a).TrimEnd('\\', '/');
            list.Add(n.Length > 0 ? n : tree.DisplayName(a));
        }

        return list;
    }

    /// <summary>Whether the first <paramref name="k"/> names (nearest first) of two ancestor lists are the same (a list with fewer names differs).</summary>
    private static bool SameSuffix(List<string> a, List<string> b, int k) => a.Take(k).SequenceEqual(b.Take(k), StringComparer.Ordinal);

    /// <summary>The separator of the tree's paths for this folder: '\' when its full path is a Windows one, else '/'.</summary>
    private static string Separator(FsTree tree, int id)
    {
        var path = tree.FullPath(id);
        return path.Contains('\\') && !path.StartsWith('/') ? "\\" : "/";
    }
}
