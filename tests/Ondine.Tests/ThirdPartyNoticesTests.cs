using System.Text.Json;
using AwesomeAssertions;

namespace Oire.Ondine.Tests;

/// <summary>
/// THIRD-PARTY-NOTICES.txt covers every package ondine.exe carries and the MonoTorrent file Ondine
/// copied. A package added to the app fails this test until its license is added to the file. Adapted
/// from PlanCake's (https://github.com/Oire/plan-cake, <c>tests/PlanCake.Tests/ThirdPartyNoticesTests.cs</c>).
/// </summary>
public class ThirdPartyNoticesTests {
    private const string NoticesFile = "THIRD-PARTY-NOTICES.txt";

    /// <summary>
    /// The packages the app depends on at run time, directly or not, from ondine.deps.json (build-only
    /// packages such as GitVersion and the analyzers are not in it). The Windows SDK projection that
    /// the Windows target brings is listed as <c>runtimepack.&lt;name&gt;</c>; the prefix is dropped.
    /// </summary>
    private static List<string> RuntimePackages() {
        using var deps = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ondine.deps.json")));
        var target = deps.RootElement.GetProperty("targets").EnumerateObject()
            .First(candidate => candidate.Value.EnumerateObject().Any()).Value;
        var libraries = target.EnumerateObject().ToDictionary(library => library.Name, library => library.Value);
        var app = libraries.Keys.Single(name => name.StartsWith("ondine/", StringComparison.OrdinalIgnoreCase));
        var found = new List<string>();
        var pending = new Queue<string>([app]);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { app };

        while (pending.TryDequeue(out var current)) {
            if (!libraries[current].TryGetProperty("dependencies", out var dependencies)) {
                continue;
            }

            foreach (var dependency in dependencies.EnumerateObject()) {
                var key = $"{dependency.Name}/{dependency.Value.GetString()}";

                if (libraries.ContainsKey(key) && seen.Add(key)) {
                    found.Add(dependency.Name.Replace("runtimepack.", "", StringComparison.Ordinal));
                    pending.Enqueue(key);
                }
            }
        }

        return found;
    }

    private static string ReadNotices() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, NoticesFile));

    [Fact]
    public void Notices_AreCopiedToTheOutput() {
        File.Exists(Path.Combine(AppContext.BaseDirectory, NoticesFile)).Should().BeTrue(
            "the app project copies the notices next to ondine.exe, and from there next to the tests");
    }

    [Fact]
    public void Notices_NameEveryPackageTheAppCarries() {
        var notices = ReadNotices();
        var packages = RuntimePackages();

        packages.Should().Contain(["MonoTorrent", "WxKit"], "the walk over ondine.deps.json finds the app's packages");
        packages.Where(package => !notices.Contains(package, StringComparison.OrdinalIgnoreCase))
            .Should().BeEmpty("every package bundled into ondine.exe needs its license in THIRD-PARTY-NOTICES.txt");
    }

    [Fact]
    public void Notices_CreditTheCopiedMonoTorrentFile() {
        var notices = ReadNotices();

        notices.Should().Contain("UdpTrackerConnection.cs");
        notices.Should().Contain("BoundUdpTrackerConnection.cs");
        notices.Should().Contain("Copyright (C) 2007 Eric Butler");
    }
}
