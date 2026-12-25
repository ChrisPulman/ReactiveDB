// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Data.Files;

/// <summary>Checks that files which hold far more than their size are stopped until the user allows them.</summary>
public sealed class LimitTests
{
    /// <summary>A small compressed file with gigabytes of the same line is stopped, and is read after it was allowed.</summary>
    /// <param name="extension">Compression, which selects a different reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(".gz")]
    [Arguments(".br")]
    public async Task StopsHugeText(string extension)
    {
        const string sql = "SELECT count(*) AS n FROM ";
        using var directory = new TemporaryDirectory();

        // On macOS the temporary directory is reached through a link, and the limits belong to the real file.
        var path = LinkedPath.Resolve(directory.File($"huge.csv{extension}"));
        await WriteAsync(path);
        await using var session = await FileSession.OpenAsync(path, CancellationToken.None);
        var source = session.Source((await SessionReader.ItemsAsync(session, null)).GetAt(0).Value);
        var exceeded = new List<string>();
        using var subscription = FileLimits.Exceeded.Subscribe(error => exceeded.Add(error.FilePath));
        FileLimits.Set(path, 1 << 20);
        await Assert.That(() => SessionReader.TextAsync(session, sql + source)).Throws<FileLimitException>().WithMessageContaining("huge.csv");
        await Assert.That(exceeded).Contains(path);
        FileLimits.Allow(path);
        await Assert.That(await SessionReader.TextAsync(session, sql + source)).IsEqualTo("300000");
    }

    /// <summary>Writes 300,000 equal lines.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>Completion of the write.</returns>
    private static async Task WriteAsync(string path)
    {
        const int lines = 300_000;
        await using var file = File.Create(path);
        await using Stream stream = path.EndsWith(".gz", StringComparison.Ordinal) ? new GZipStream(file, CompressionLevel.Fastest) : new BrotliStream(file, CompressionLevel.Fastest);
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync("a,b\n");
        for (var line = 0; line < lines; line++)
        {
            await writer.WriteAsync("same,line\n");
        }
    }
}
