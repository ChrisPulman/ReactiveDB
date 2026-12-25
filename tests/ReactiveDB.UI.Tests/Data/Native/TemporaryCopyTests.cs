// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;

namespace ReactiveDB.UI.Tests.Data.Native;

/// <summary>Tests that private copies of databases do not stay on the disk.</summary>
public sealed class TemporaryCopyTests
{
    /// <summary>Name of a copy.</summary>
    private const string Name = "copy.dbrx";

    /// <summary>A copy of a program that did not end properly is removed later. Copies that are open or new stay.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemovesAbandonedCopies()
    {
        using var directory = new TemporaryDirectory();
        var paths = Array.ConvertAll((string[])["abandoned", "open", "new"], name => directory.File(TemporaryCopy.Prefix + name));
        foreach (var path in paths)
        {
            _ = Directory.CreateDirectory(path);
            await using var closed = await SourceFactory.OpenDatabaseAsync(Path.Combine(path, Name), true, CancellationToken.None);
        }

        await using var session = await SourceFactory.OpenDatabaseAsync(Path.Combine(paths[1], Name), false, CancellationToken.None);
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        foreach (var path in paths.AsSpan(0, paths.Length - 1))
        {
            Directory.SetLastWriteTimeUtc(path, now.AddDays(-1));
        }

        TemporaryCopy.DeleteAbandoned(directory.Path, now.AddHours(-1));
        await Assert.That(string.Join(',', Array.ConvertAll(paths, Directory.Exists))).IsEqualTo("False,True,True");
    }
}
