// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>A dynamic view from an earlier release, which kept the quotes of ordinary names in its labels, still opens.</summary>
public sealed class SqlQuotedLabelUpgradeTests
{
    /// <summary>Source of the views.</summary>
    private const string Setup = "CREATE TABLE t (a INTEGER, b INTEGER, \"c c\" INTEGER); INSERT INTO t VALUES (1, 2, 3);";

    /// <summary>The stored labels stay public and the query is read after a checkpoint too.</summary>
    /// <param name="sql">View definition without quotes.</param>
    /// <param name="stored">Text of the journal entry.</param>
    /// <param name="earlier">Text that the earlier release wrote.</param>
    /// <param name="labels">Expected labels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE VIEW v AS PIVOT t ON b USING sum(a), max(a)", "sum(a)", "sum(\\u0022a\\u0022)", "c c|2_sum(\"a\")|2_max(a)")]
    [Arguments("CREATE VIEW v AS SELECT a + 1 FROM (PIVOT t ON b USING sum(b) GROUP BY a)", "a \\u002B 1", "\\u0022a\\u0022 \\u002B 1", "\"a\" + 1")]
    [Arguments("CREATE VIEW v (x) AS SELECT a + 1 FROM (PIVOT t ON b USING sum(b) GROUP BY a)", "a \\u002B 1", "\\u0022a\\u0022 \\u002B 1", "x")]
    [Arguments("CREATE VIEW v AS PIVOT t ON b USING sum(\"c c\"), max(a)", "max(a)", "max(\\u0022a\\u0022)", "2_sum(\"c c\")|2_max(\"a\")")]
    [Arguments("CREATE VIEW v AS PIVOT t ON b USING sum(\"c c\"), max(\"c c\")", "", "", "a|2_sum(\"c c\")|2_max(\"c c\")")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Opens(string sql, string stored, string earlier, string labels) => WithPathAsync(async path =>
    {
        var token = CancellationToken.None;
        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            _ = await file.ExecuteBatchAsync(Setup, token);
            _ = await file.ExecuteSqlAsync(sql, token);
        }

        if (stored.Length != 0)
        {
            await RewriteAsync(path, stored, earlier);
        }

        await using (var file = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await Assert.That(await LabelsAsync(file.Current)).IsEqualTo(labels);
            await file.CheckpointAsync(token);
        }

        await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
        await Assert.That(await LabelsAsync(reopened.Current)).IsEqualTo(labels);
        _ = await reopened.ExecuteSqlAsync("INSERT INTO t VALUES (1, 7, 3)", token);
        if (sql.Contains("AS PIVOT", StringComparison.Ordinal))
        {
            await Assert.That(async () => await LabelsAsync(reopened.Current)).Throws<FormatException>();
        }
    });

    /// <summary>Replaces text in the last journal entry and writes its new digest.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="stored">Current text.</param>
    /// <param name="earlier">New text.</param>
    /// <returns>Completion.</returns>
    private static async Task RewriteAsync(string path, string stored, string earlier)
    {
        var journal = Directory.GetFiles($"{path}.wal", "*.wal");
        Array.Sort(journal, StringComparer.Ordinal);
        var entry = await File.ReadAllBytesAsync(journal[^1]);
        var text = Encoding.UTF8.GetString(entry.AsSpan(SHA256.HashSizeInBytes));
        var changed = text.Replace(stored, earlier, StringComparison.Ordinal);
        await Assert.That(changed).IsNotEqualTo(text);
        var payload = Encoding.UTF8.GetBytes(changed);
        await File.WriteAllBytesAsync(journal[^1], [.. SHA256.HashData(payload), .. payload]);
    }

    /// <summary>Reads the labels of the view.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <returns>Labels.</returns>
    private static async Task<string> LabelsAsync(DatabaseSnapshot snapshot)
    {
        var rows = await snapshot.QuerySql("SELECT * FROM v", CancellationToken.None).ToArrayAsync();
        return string.Join('|', rows[0].Keys);
    }
}
