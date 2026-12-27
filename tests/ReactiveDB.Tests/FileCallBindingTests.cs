// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.Tests;

/// <summary>Checks lexical file-call binding and private source names.</summary>
public sealed class FileCallBindingTests
{
    /// <summary>Two independent file sources.</summary>
    private const int SourceCount = 2;

    /// <summary>Leaves ordinary SQL, quoted text and commented calls unchanged.</summary>
    /// <param name="sql">Statement without an actual supported file call.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("SELECT value FROM ordinary")]
    [Arguments("SELECT 'FROM read_csv(''missing.csv'')' AS text FROM ordinary")]
    [Arguments("SELECT \"FROM read_json('missing.json')\" FROM ordinary")]
    [Arguments("SELECT value FROM ordinary -- JOIN glob('missing')")]
    [Arguments("SELECT value FROM other_reader('data.csv')")]
    public async Task NoFileCall_LeavesStatementUnchanged(string sql)
    {
        var result = SqlFileCalls.Bind(sql);
        await Assert.That(result.Sql).IsEqualTo(sql);
        await Assert.That(result.Sources.Count).IsEqualTo(0);
    }

    /// <summary>Avoids both SQL text collisions and names assigned to previous calls.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PrivateBindings_AvoidTextAndPriorSourceCollisions()
    {
        const string first = "__file_source_1";
        const string second = "__file_source_2";
        const string sql = "SELECT a.id FROM read_csv('__file_source_0') a JOIN read_json('other.json') b ON a.id = b.id";
        var result = SqlFileCalls.Bind(sql);
        await Assert.That(result.Sources.Count).IsEqualTo(SourceCount);
        await Assert.That(result.Sources.ContainsKey("__file_source_0")).IsFalse();
        await Assert.That(result.Sources.ContainsKey(first)).IsTrue();
        await Assert.That(result.Sources.ContainsKey(second)).IsTrue();
        await Assert.That(result.Sources[first].Function).IsEqualTo("read_csv");
        await Assert.That(result.Sources[first].Options.Paths[0]).IsEqualTo("__file_source_0");
        await Assert.That(result.Sources[second].Function).IsEqualTo("read_json");
        await Assert.That(result.Sources[second].Options.Paths[0]).IsEqualTo("other.json");
        await Assert.That(result.Sql).IsEqualTo("SELECT a.id FROM __file_source_1 a JOIN __file_source_2 b ON a.id = b.id");
    }

    /// <summary>Skips catalog names using the supplied case-insensitive name set.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task PrivateBindings_AvoidReservedCatalogNames()
    {
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "__FILE_SOURCE_0", "__FILE_SOURCE_1" };
        var result = SqlFileCalls.Bind("SELECT id FROM read_csv('data.csv')", reserved);
        await Assert.That(result.Sources.Count).IsEqualTo(1);
        await Assert.That(result.Sources.ContainsKey("__file_source_2")).IsTrue();
        await Assert.That(result.Sql).IsEqualTo("SELECT id FROM __file_source_2 AS read_csv");
    }

    /// <summary>Nested recognition errors must never expose the signed source in the input or inner exception.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CatalogLookupTimeoutRedactsSignedInput()
    {
        const string sql = "SELECT id FROM read_csv('https://example.test/items.csv?signature=private')";
        var names = new SortedSet<string>(Comparer<string>.Create(static (_, _) =>
            throw new RegexMatchTimeoutException(sql, "catalog", TimeSpan.FromSeconds(1)))) { "items" };
        var error = await Assert.That(() => SqlFileCalls.Bind(sql, names)).Throws<TimeoutException>();
        await Assert.That(error!.Message).IsEqualTo("SQL file source recognition timed out.");
        await Assert.That(error.InnerException).IsNull();
    }

    /// <summary>Reads the file when an identically named private-source candidate exists on the search path.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CatalogNameOnSearchPath_DoesNotShadowFileSource()
    {
        const int fileValue = 7;
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("items.csv"), "id\n7\n");
        var database = root.Database;
        _ = await database.ExecuteBatchAsync(
            "CREATE SCHEMA sales; CREATE TABLE sales.__file_source_0 (id INTEGER); "
            + "INSERT INTO sales.__file_source_0 VALUES (99); SET search_path = 'sales,main'", CancellationToken.None);
        var row = await database.QueryFilesSqlAsync("SELECT id FROM read_csv('items.csv', header=true, columns={'id':'INTEGER'})", CancellationToken.None).SingleAsync();
        await Assert.That(row["id"]).IsEqualTo(fileValue);
    }
}
