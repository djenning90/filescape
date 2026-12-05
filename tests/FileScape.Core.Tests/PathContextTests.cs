using FileScape.Core.Interaction;
using FileScape.Core.Model;
using FileScape.Core.Scanning;

namespace FileScape.Core.Tests;

/// <summary>
/// The path context of a far world's name (AD-107, LSKY-16, design 2.7.2): the shortest ancestor suffix that tells a folder
/// from others with the same name drawn in the sky, at least the parent, at most three names and 48 characters; and the
/// card's middle-ellipsised full path.
/// </summary>
public class PathContextTests
{
    /// <summary>
    /// root ─ Work ─ alpha ─ src (3) ─ docs (4)
    ///      │      └ beta ─ src (6)
    ///      └ Home ─ alpha ─ src (9)
    ///             └ Notes (10)
    /// and a deep chain under Home for the length limit.
    /// </summary>
    private static FsTree Tree()
    {
        var tree = new FsTree(new DataSourceInfo(DataOrigin.Synthetic, "synthetic://names", "names"));
        var batch = new ScanBatch();
        void Add(int id, int parent, string name) =>
            batch.NewNodes.Add(new NodeRecord(id, parent, name, NodeKind.Directory, 0, 0, 0, null, null, null, 0, DirScanState.Complete));
        Add(0, -1, "root");
        Add(1, 0, "Work");
        Add(2, 1, "alpha");
        Add(3, 2, "src");
        Add(4, 3, "docs");
        Add(5, 1, "beta");
        Add(6, 5, "src");
        Add(7, 0, "Home");
        Add(8, 7, "alpha");
        Add(9, 8, "src");
        Add(10, 7, "Notes");
        Add(11, 7, "a-folder-with-a-really-quite-long-name-indeed");
        Add(12, 11, "another-folder-whose-name-goes-on-and-on");
        Add(13, 12, "src");
        tree.Apply(batch);
        return tree;
    }

    [Fact]
    public void With_no_namesake_the_parent_alone_is_shown()
    {
        var tree = Tree();
        PathContext.Distinguishing(tree, 10, [3, 6, 9]).Should().Be("Home");
        PathContext.Distinguishing(tree, 3, []).Should().Be("alpha");
    }

    [Fact]
    public void Namesakes_get_just_enough_ancestors_to_differ()
    {
        var tree = Tree();
        PathContext.Distinguishing(tree, 3, [3, 6]).Should().Be("alpha", "the other src is under beta");
        PathContext.Distinguishing(tree, 6, [3, 6]).Should().Be("beta");
        PathContext.Distinguishing(tree, 3, [3, 9]).Should().Be("Work/alpha", "both are under an alpha");
        PathContext.Distinguishing(tree, 9, [3, 6, 9]).Should().Be("Home/alpha");
        PathContext.Distinguishing(tree, 3, [3, 6, 9]).Should().Be("Work/alpha");
    }

    [Fact]
    public void Two_namesakes_never_show_the_same_context()
    {
        var tree = Tree();
        int[] srcs = [3, 6, 9, 13];
        var contexts = srcs.Select(s => PathContext.Distinguishing(tree, s, srcs)).ToList();
        contexts.Distinct().Should().HaveCount(srcs.Length, string.Join(" | ", contexts));
    }

    [Fact]
    public void A_long_context_keeps_its_right_end_and_the_root_has_none()
    {
        var tree = Tree();
        var ctx = PathContext.Distinguishing(tree, 13, [13], maxNames: 3, maxChars: 48);
        ctx.Should().Be("another-folder-whose-name-goes-on-and-on", "no namesake: the parent alone, which fits");
        var cut = PathContext.Distinguishing(tree, 13, [13], maxChars: 20);
        cut.Length.Should().Be(20);
        cut.Should().StartWith(PathContext.Ellipsis).And.EndWith("goes-on-and-on");
        PathContext.Distinguishing(tree, 0, [0]).Should().BeEmpty();
        PathContext.Distinguishing(tree, 4, [4], maxNames: 1).Should().Be("src");
    }

    [Fact]
    public void Middle_ellipsis_keeps_the_start_and_the_end()
    {
        PathContext.MiddleEllipsis("short", 10).Should().Be("short");
        var p = PathContext.MiddleEllipsis(@"C:\Users\someone\Documents\Projects\FileScape\docs\briefs", 24);
        p.Length.Should().Be(24);
        p.Should().StartWith(@"C:\Users\s").And.EndWith(@"docs\briefs").And.Contain(PathContext.Ellipsis);
    }
}
