using FileScape.Core.Planets;
using FluentAssertions;
using Xunit;

namespace FileScape.Core.Tests;

/// <summary>
/// The planet view's sign ids (review): a world's name decodes to its folder for any node id the session can hold, and never
/// shares an id with a workbench card or a fixed marker (the old −100 000 − id encoding failed from id 100 000 on).
/// </summary>
public sealed class SignIdsTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(99_999)]
    [InlineData(123_456)]
    [InlineData(200_000)]
    [InlineData(SignIds.MaxNodeId)]
    public void A_world_name_decodes_to_its_folder_and_is_never_a_bench_card(int id)
    {
        SignIds.WorldOf(SignIds.World(id)).Should().Be(id);
        SignIds.BenchOf(SignIds.World(id)).Should().Be(-1);
        SignIds.BenchOf(SignIds.Bench(id)).Should().Be(id);
        SignIds.WorldOf(SignIds.Bench(id)).Should().Be(-1);
        SignIds.World(id).Should().BeLessThan(SignIds.ReservedFloor);
    }

    [Fact]
    public void Markers_and_node_ids_are_not_worlds()
    {
        foreach (var marker in new[] { -1, -1000, -1500, -300_000, -400_000, SignIds.ReservedFloor, 0, 42 }) SignIds.WorldOf(marker).Should().Be(-1);
    }
}
