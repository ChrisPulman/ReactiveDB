// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks that files with malformed tuple and union values are rejected as a whole (NESTED-21).</summary>
public sealed class TaggedFileRejectionTests
{
    /// <summary>Stored tuple of the valid row.</summary>
    private const string Pair = """["1","one"]""";

    /// <summary>Stored union of the valid row.</summary>
    private const string Choice = """{"i":"7"}""";

    /// <summary>Stored tuple with a union inside a list of the valid row.</summary>
    private const string Nested = """["2",{"s":"deep"}]""";

    /// <summary>Damaged checkpoints and journals fail to open, keep their bytes, and open completely after repair.</summary>
    /// <param name="from">Valid stored value.</param>
    /// <param name="to">Malformed stored value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Pair, "[]")]
    [Arguments(Pair, """["1"]""")]
    [Arguments(Pair, """["1","one","extra"]""")]
    [Arguments(Pair, """{"1":"one"}""")]
    [Arguments(Pair, """["word","one"]""")]
    [Arguments(Pair, """["2147483648","one"]""")]
    [Arguments(Pair, """[["1"],"one"]""")]
    [Arguments(Choice, "{}")]
    [Arguments(Choice, """{"i":"7","s":"x"}""")]
    [Arguments(Choice, """{"i":"7","i":"8"}""")]
    [Arguments(Choice, """{"unknown":"7"}""")]
    [Arguments(Choice, """{"i":"word"}""")]
    [Arguments(Choice, """{"i":{"i":"7"}}""")]
    [Arguments(Choice, """["i","7"]""")]
    [Arguments(Nested, """["2"]""")]
    [Arguments(Nested, """["2",{"s":"deep"},"3"]""")]
    [Arguments(Nested, """["2",{}]""")]
    [Arguments(Nested, """["2",{"unknown":"deep"}]""")]
    [Arguments(Nested, """["2",{"i":"1","s":"deep"}]""")]
    [Arguments(Nested, """["2",{"i":"deep"}]""")]
    public async Task RejectsFile(string from, string to)
    {
        foreach (var checkpoint in new[] { true, false })
        {
            using var root = new TransferRoot();
            var path = root.Combine("tagged.dbrx");
            await CreateAsync(path, checkpoint);
            var file = checkpoint ? path : Directory.GetFiles($"{path}.wal", "*.wal")[0];
            var original = await File.ReadAllBytesAsync(file, CancellationToken.None);
            var text = Encoding.UTF8.GetString(original.AsSpan(SHA256.HashSizeInBytes));
            await Assert.That(text).Contains(from);
            var payload = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
            byte[] damaged = [.. SHA256.HashData(payload), .. payload];
            await File.WriteAllBytesAsync(file, damaged, CancellationToken.None);

            DatabaseFile? opened = null;
            await Assert.That(async () => opened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(opened).IsNull();
            await Assert.That(Convert.ToHexString(await File.ReadAllBytesAsync(file, CancellationToken.None))).IsEqualTo(Convert.ToHexString(damaged));

            await File.WriteAllBytesAsync(file, original, CancellationToken.None);
            await using var repaired = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(await TransferRoot.RowsAsync(repaired.Current, "SELECT v FROM healthy")).IsEquivalentTo(["v=String:kept;"]);
            await Assert.That(await TransferRoot.RowsAsync(
                repaired.Current,
                "SELECT pair[1] AS a, pair[2] AS b, union_tag(choice) AS tag, union_extract(choice, 'i') AS i, union_extract(items.p[1][2], 's') AS s FROM tagged"))
                .IsEquivalentTo(["a=Int32:1;b=String:one;tag=String:i;i=Int32:7;s=String:deep;"]);
        }
    }

    /// <summary>Creates a file with a healthy table before the table that holds the tagged values.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="checkpoint">Whether the tagged row is in the checkpoint instead of the journal.</param>
    /// <returns>Completion.</returns>
    private static async Task CreateAsync(string path, bool checkpoint)
    {
        const string insert = "INSERT INTO tagged VALUES (1, ROW(1, 'one'), union_value(i := 7), {'p': [ROW(2, union_value(s := 'deep'))]})";
        var token = CancellationToken.None;
        await using var file = await DatabaseFile.OpenAsync(path, new(), token);
        _ = await file.ExecuteSqlAsync("CREATE TABLE healthy (id INTEGER PRIMARY KEY, v VARCHAR)", token);
        _ = await file.ExecuteSqlAsync("INSERT INTO healthy VALUES (1, 'kept')", token);
        _ = await file.ExecuteSqlAsync(
            "CREATE TABLE tagged (id INTEGER PRIMARY KEY, pair TUPLE(INTEGER, VARCHAR), choice UNION(i INTEGER, s VARCHAR), "
            + "items STRUCT(p TUPLE(INTEGER, UNION(i INTEGER, s VARCHAR))[]))",
            token);
        if (checkpoint)
        {
            _ = await file.ExecuteSqlAsync(insert, token);
        }

        await file.CheckpointAsync(token);
        if (!checkpoint)
        {
            _ = await file.ExecuteSqlAsync(insert, token);
        }
    }
}
