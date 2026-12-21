// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.Verification;

namespace ReactiveDB.Tests;

/// <summary>Checks the release package catalog and artifact integrity gates.</summary>
public sealed class ReleasePackagesTests
{
    /// <summary>Every dependency must precede its consumers in the publication order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublicationOrder()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in ReleasePackages.Ids)
        {
            foreach (var dependency in ReleasePackages.Dependencies(id))
            {
                await Assert.That(seen.Contains(dependency)).IsTrue();
            }

            await Assert.That(seen.Add(id)).IsTrue();
        }

        await Assert.That(static () => ReleasePackages.Dependencies(null)).Throws<InvalidDataException>();
        await Assert.That(static () => ReleasePackages.Dependencies(string.Empty)).Throws<InvalidDataException>();
        await Assert.That(static () => ReleasePackages.Dependencies("ReactiveDB.UnlistedAdapter")).Throws<InvalidDataException>();
    }

    /// <summary>Rejects lookalike package IDs even when the length and prefix match.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsLookalikes()
    {
        foreach (var id in ReleasePackages.Ids)
        {
            for (var index = 0; index < id.Length; index++)
            {
                var candidate = string.Concat(id.AsSpan(0, index), "_", id.AsSpan(index + 1));
                await Assert.That(() => ReleasePackages.Dependencies(candidate)).Throws<InvalidDataException>();
            }
        }
    }

    /// <summary>Checks tracked projects even when a new library is absent from the solution.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TrackedProjects()
    {
        var paths = new List<string>();
        foreach (var id in ReleasePackages.Ids)
        {
            paths.Add($"src/{id}/{id}.csproj");
        }

        var tree = $"{string.Join('\0', paths)}\0src/README.md\0src/Example.csproj.bak\0";
        ReleasePackages.ValidateSourceTree(tree);
        await Assert.That(() => ReleasePackages.ValidateSourceTree($"{tree}src/New adapter/New.CSPROJ\0")).Throws<InvalidDataException>();
        await Assert.That(static () => ReleasePackages.ValidateSourceTree(string.Empty)).Throws<InvalidDataException>();
    }

    /// <summary>Checks solution membership independently of project order or path separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SolutionMembership()
    {
        var paths = new List<string>();
        foreach (var id in ReleasePackages.Ids)
        {
            paths.Add($"src\\{id}\\{id}.csproj");
        }

        paths.Reverse();
        ReleasePackages.ValidateProjects(paths);
        paths.Add(paths[0]);
        await Assert.That(() => ReleasePackages.ValidateProjects(paths)).Throws<InvalidDataException>();
        paths[^1] = "src/Unknown/Unknown.csproj";
        await Assert.That(() => ReleasePackages.ValidateProjects(paths)).Throws<InvalidDataException>();
        paths.RemoveAt(paths.Count - 1);
        paths.RemoveAt(0);
        await Assert.That(() => ReleasePackages.ValidateProjects(paths)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects missing, empty, unexpected and mixed-version release archives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArtifactValidation()
    {
        const string fixture = "fixture";
        const string version = "1.2.3";
        var directory = Directory.CreateTempSubdirectory("reactivedb-catalog-");
        try
        {
            var files = new List<string>();
            foreach (var id in ReleasePackages.Ids)
            {
                files.Add(Path.Combine(directory.FullName, $"{id}.{version}.nupkg"));
                files.Add(Path.Combine(directory.FullName, $"{id}.{version}.snupkg"));
            }

            foreach (var file in files)
            {
                await File.WriteAllTextAsync(file, fixture);
            }

            ReleasePackages.Validate(directory.FullName, version);
            foreach (var file in files)
            {
                var other = file.Replace(version, "9.8.7", StringComparison.Ordinal);
                File.Move(file, other);
                await RejectAsync();
                File.Delete(other);
                await RejectAsync();
                await File.WriteAllTextAsync(file, string.Empty);
                await RejectAsync();
                await File.WriteAllTextAsync(file, fixture);
            }

            await File.WriteAllTextAsync(Path.Combine(directory.FullName, $"Unexpected.{version}.nupkg"), fixture);
            await RejectAsync();
        }
        finally
        {
            directory.Delete(true);
        }

        async Task RejectAsync() => await Assert.That(() => ReleasePackages.Validate(directory.FullName, version)).Throws<InvalidDataException>();
    }
}
