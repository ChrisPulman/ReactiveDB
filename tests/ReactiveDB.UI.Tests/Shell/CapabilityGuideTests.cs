// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Sources;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Runs the examples in the chapter of the user guide about everything that is possible.</summary>
public sealed class CapabilityGuideTests
{
    /// <summary>Start of an example.</summary>
    private const string Opening = "```sql\n";

    /// <summary>End of an example.</summary>
    private const string Closing = "```";

    /// <summary>Every example runs in an editor of the sample database, and those that read return rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExamplesRun()
    {
        using var directory = new TemporaryDirectory();
        await File.WriteAllTextAsync(directory.File("notes.txt"), "text");
        var text = (await File.ReadAllTextAsync(Path.Combine(CommandGuideTests.Root(), "docs", "ui-guide", "capabilities.md"))).ReplaceLineEndings("\n");
        var examples = text.Split(Opening)[1..];
        await Assert.That(examples.Length).IsGreaterThan(1);
        foreach (var example in examples)
        {
            var sql = example[..example.IndexOf(Closing, StringComparison.Ordinal)];
            var isRead = !sql.StartsWith("BEGIN", StringComparison.Ordinal) && !sql.StartsWith("MERGE", StringComparison.Ordinal) && !sql.StartsWith("COPY", StringComparison.Ordinal);
            await Assert.That(await RunAsync(sql, directory.Path) > 0).IsEqualTo(isRead).Because(sql);
        }

        await Assert.That(File.Exists(directory.File("stores.csv"))).IsTrue();
    }

    /// <summary>Runs a script in an editor of a new sample database.</summary>
    /// <param name="sql">Script.</param>
    /// <param name="folder">Working folder.</param>
    /// <returns>Rows of the last result.</returns>
    private static async Task<int> RunAsync(string sql, string folder)
    {
        await using var session = (NativeSession)await SampleShop.CreateAsync(1, CancellationToken.None);
        session.WorkingFolder = folder;
        await using var channel = session.OpenChannel();
        var count = 0;
        await foreach (var result in channel.ExecuteAsync(sql, new(0), CancellationToken.None))
        {
            count = result.Rows is { } rows ? await rows.Rows.CountAsync() : 0;
        }

        return count;
    }
}
