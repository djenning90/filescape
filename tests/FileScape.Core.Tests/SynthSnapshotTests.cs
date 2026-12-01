using System.Security.Cryptography;

namespace FileScape.Core.Tests;

/// <summary>
/// The vendored FileScape Synth snapshot (<c>external/filescape-synth/</c>) is exactly what its manifest says: every file
/// listed in <c>SHA256SUMS</c> has that SHA-256, and no other file is there (build output aside).
/// <para>Why it exists: the snapshot is a pinned copy of the upstream synth repository (its <c>PROVENANCE.md</c> names the
/// commit), and there must be one synth implementation. A local edit here would silently fork it, so it fails this fast
/// test instead; fixes go upstream and come back through <c>tools/update-synth.sh</c>.</para>
/// <para>What a change must preserve: the manifest format (<c>sha256sum</c>'s "hash, two spaces, relative path" with
/// forward slashes) and the exclusions (the build's bin/obj folders on either host). Byte-exact on Windows too, because
/// <c>.gitattributes</c> keeps git from converting the snapshot's line endings.</para>
/// </summary>
public class SynthSnapshotTests
{
    /// <summary>Build output folders that may appear inside the snapshot (WSL and Windows builds) and are not part of it.</summary>
    private static readonly HashSet<string> BuildFolders = ["bin", "obj", "bin.win", "obj.win"];

    private static string SnapshotDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "FileScape.sln"))) dir = dir.Parent;
        dir.Should().NotBeNull("the tests run inside the repository");
        return Path.Combine(dir!.FullName, "external", "filescape-synth");
    }

    private static Dictionary<string, string> Manifest(string snapshot)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in File.ReadAllLines(Path.Combine(snapshot, "SHA256SUMS")))
        {
            if (line.Length == 0) continue;
            var parts = line.Split("  ", 2);
            parts.Should().HaveCount(2, $"a manifest line is \"hash  path\": {line}");
            entries.Add(parts[1], parts[0]);
        }

        return entries;
    }

    [Fact]
    public void Every_file_matches_the_manifest()
    {
        var snapshot = SnapshotDir();
        var manifest = Manifest(snapshot);
        // Synth 0.6: the engine folder carries its own build settings and version (copy-out, PORT-1); the snapshot's root
        // Directory.Build.props only imports them, so both must be there for the bank and the engine to build.
        manifest.Should().ContainKeys("LICENSE", "PROVENANCE.md", "Directory.Build.props", "src/FileScape.Synth/Directory.Build.props", "src/FileScape.Synth/FileScape.Synth.csproj", "banks/FileScapeMusic/src/FileScape.Synth.FileScapeMusic.csproj", "godot/SynthPlayer.cs");
        var wrong = new List<string>();
        foreach (var (path, hash) in manifest)
        {
            var file = Path.Combine(snapshot, path.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(file)) { wrong.Add($"{path}: missing"); continue; }
            var actual = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
            if (actual != hash) wrong.Add($"{path}: {actual}, manifest {hash}");
        }

        wrong.Should().BeEmpty("the snapshot is a read-only copy of the upstream commit in PROVENANCE.md: fix the upstream and run tools/update-synth.sh");
    }

    [Fact]
    public void No_file_is_outside_the_manifest()
    {
        var snapshot = SnapshotDir();
        var manifest = Manifest(snapshot);
        var extra = Directory.EnumerateFiles(snapshot, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(snapshot, f).Replace(Path.DirectorySeparatorChar, '/'))
            .Where(rel => rel != "SHA256SUMS" && !rel.Split('/')[..^1].Any(BuildFolders.Contains))
            .Where(rel => !manifest.ContainsKey(rel))
            .ToList();
        extra.Should().BeEmpty("only tools/update-synth.sh adds files to the snapshot");
    }
}
