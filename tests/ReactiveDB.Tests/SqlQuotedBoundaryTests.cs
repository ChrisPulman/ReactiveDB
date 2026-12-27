// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks boundary labels when quoted names cross result and recovery boundaries.</summary>
public sealed class SqlQuotedBoundaryTests
{
    /// <summary>Unquoted column label.</summary>
    private const string Ordinary = "ordinary";

    /// <summary>Encoded spelling for a label containing a space.</summary>
    private const string Spaced = "_\u02BAa\u02BA0020b";

    /// <summary>Path and catalog-key decoding preserves ordinary and encoded spelling.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecodesOrdinaryAndEncodedKeys()
    {
        await Assert.That(SqlQuotedNames.DecodePath("ordinary.value")).IsEqualTo("ordinary.value");
        await Assert.That(SqlQuotedNames.DecodePath($"ordinary.{Spaced}")).IsEqualTo("ordinary.a b");
        await Assert.That(SqlQuotedNames.DecodePath($"{Spaced}.{Spaced}")).IsEqualTo("a b.a b");
        await Assert.That(SqlQuotedNames.DecodeKey(Spaced)).IsEqualTo("a b");
        await Assert.That(SqlQuotedNames.DecodeKey(Ordinary)).IsEqualTo(Ordinary);
        await Assert.That(SqlQuotedNames.DecodeKey($"ordinary{SqlSchemaNames.Separator}{Spaced}"))
            .IsEqualTo($"ordinary{SqlSchemaNames.Separator}a b");
    }

    /// <summary>A terminal label colon remains text while a cast lowers its identifier.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinguishesTerminalLabelFromCast()
    {
        const string incomplete = "SELECT {\"a b\":";
        await Assert.That(SqlQuotedNames.Lower(incomplete)).IsEqualTo(incomplete);
        await Assert.That(SqlQuotedNames.Lower("SELECT \"a b\"::INTEGER")).IsEqualTo($"SELECT {Spaced}::INTEGER");
        var database = new Database();
        await Assert.That(async () => await database.Current.QuerySql(incomplete, CancellationToken.None).CountAsync())
            .Throws<FormatException>();
        await Assert.That((await database.Current.QuerySql("SELECT 1::INTEGER AS \"a b\"", CancellationToken.None).SingleAsync())["a b"])
            .IsEqualTo(1);
    }

    /// <summary>Mixed labels remap values and keep valid labels; canceled enumeration fails.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RemapsMixedResultLabels()
    {
        var database = new Database();
        var token = CancellationToken.None;
        var rows = database.Current.QuerySql("SELECT 1 AS original, 2 AS ordinary", token);
        var input = new SqlResult(["original", Ordinary], rows);
        await Assert.That(SqlQuotedNames.Name(input, Spaced, token)).IsEqualTo(input);
        var valid = SqlQuotedNames.Name(new(["a b", Ordinary], database.Current.QuerySql("SELECT 1 AS \"a b\", 2 AS ordinary", token)), Spaced, token);
        await Assert.That(string.Join(',', valid.Names)).IsEqualTo($"{Spaced},ordinary");
        var row = await valid.Rows.SingleAsync(token);
        await Assert.That(row[Spaced]).IsEqualTo(1);
        const int expectedOrdinary = 2;
        await Assert.That(row[Ordinary]).IsEqualTo(expectedOrdinary);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await valid.Rows.SingleAsync(cancellation.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Recovery preserves expression labels but encodes identifiers even when their text also occurs in a literal.</summary>
    /// <param name="definition">Stored query.</param>
    /// <param name="label">Stored label.</param>
    /// <param name="expected">Recovered internal label.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 'a b'", "'a b'", "'a b'")]
    [Arguments("SELECT 'a b' AS \"a b\"", "a b", Spaced)]
    [Arguments("SELECT 1 AS \"a b\"", "a b", Spaced)]
    public async Task RestoresViewLabels(string definition, string label, string expected)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(new[] { definition, label }));
        var view = SqlView.Read(document.RootElement);
        using var names = ((ITableState)view).ColumnNames.GetEnumerator();
        await Assert.That(names.MoveNext()).IsTrue();
        await Assert.That(names.Current).IsEqualTo(expected);
        await Assert.That(names.MoveNext()).IsFalse();
        await Assert.That(SqlQuotedNames.Decode(expected)).IsEqualTo(label);
    }
}
