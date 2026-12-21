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

        await Assert.That(static () => ReleasePackages.Dependencies("Unexpected")).Throws<InvalidDataException>();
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
