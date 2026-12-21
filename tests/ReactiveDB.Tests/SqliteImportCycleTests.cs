// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks imported foreign keys resolve cyclic and forward self references after all rows load.</summary>
public sealed class SqliteImportCycleTests
{
    /// <summary>Source table name.</summary>
    private const string ParentName = "parent";

    /// <summary>Checks arbitrary table selection order imports valid cycles and enforces later parent deletes.</summary>
    /// <param name="reverse">Whether the referenced table is selected first.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ImportsCyclesBeforeEnforcingReferences(bool reverse)
    {
        await using var data = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(data, true, CancellationToken.None);
        var destination = new Database();
        string[] tables = reverse ? ["self_rows", "right_rows", "left_rows"] : ["left_rows", "right_rows", "self_rows"];
        var result = await SqliteMigration.ImportTablesAsync(destination, source, tables, 1, CancellationToken.None);
        const long importedRows = 4;
        await Assert.That(result.Rows).IsEqualTo(importedRows);
        await Assert.That(result.Atomic).IsTrue();
        var left = await destination.Current.QuerySql("SELECT parent FROM left_rows WHERE id = 1", CancellationToken.None).SingleAsync();
        const long rightId = 2;
        await Assert.That(left[ParentName]).IsEqualTo(rightId);
        var right = await destination.Current.QuerySql("SELECT parent FROM right_rows WHERE id = 2", CancellationToken.None).SingleAsync();
        await Assert.That(right[ParentName]).IsEqualTo(1L);
        var self = await destination.Current.QuerySql("SELECT parent FROM self_rows WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(self[ParentName]).IsEqualTo(rightId);
        var version = destination.Current.Version;
        await Assert.That(async () => await destination.ExecuteSqlAsync("DELETE FROM left_rows WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("DELETE FROM right_rows WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(async () => await destination.ExecuteSqlAsync("DELETE FROM self_rows WHERE id = 2", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(destination.Current.Version).IsEqualTo(version);
    }

    /// <summary>Returns an independently decoded portable SQLite image generated offline with winsqlite3.</summary>
    /// <returns>Caller-owned snapshot stream.</returns>
    /// <remarks>The image contains left_rows(1,2) referencing right_rows(2,1), and self_rows(1,2),(2,2).
    /// Foreign keys are declared in the source DDL; loading is performed before enabling their enforcement.</remarks>
    private static MemoryStream Fixture()
    {
        const string encoded = "G/8HAAaep7m9f4doXrytYRJNkmgimXSPS4QyaqNFElyegoZyEQ5QmHfHOm/BimtTLudFKgBv4zd3mcXDorQuEfK1pJxPB+eL/UA/K6MQoWnbQADwAQAAmg8K5dIC5N6fOKDxkJfE8HDjmw5axohbGTOfnmC5hkaJfO8cLF4000BF4rz7jZ/avOW831vcvqTxjVXH+/ZnyeRTBS3HEbfWt5gmETaaq0VgVoQvAIPugo0xuFFc1bmAbCQ5cMO9OCDyo4LUWPGJRtQeyP54UCUKrTRhouTr/TKIUsWnNKLOAA==";
        using var compressed = new MemoryStream(Convert.FromBase64String(encoded));
        using var decoder = new BrotliStream(compressed, CompressionMode.Decompress);
        var output = new MemoryStream();
        decoder.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
