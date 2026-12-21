// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks large UTF-8 ingestion through database transactions.</summary>
public sealed class ArrowWideIngestionTests
{
    /// <summary>Arrow type discriminator for large UTF-8 values.</summary>
    private const byte LargeUtf8Kind = 20;

    /// <summary>Number of valid fixture rows and decoded cells.</summary>
    private const int ValidRows = 3;

    /// <summary>Number of rows in the malformed fixture.</summary>
    private const int InvalidRows = 2;

    /// <summary>Byte offset immediately after the Unicode fixture payload.</summary>
    private const long PayloadEnd = 3;

    /// <summary>Invalid terminal offset beyond the two-byte malformed payload.</summary>
    private const long InvalidEnd = 3;

    /// <summary>Imported strings keyed by their contents.</summary>
    private static readonly TableDefinition<string, string> Values = new("wide", static value => value);

    /// <summary>Publishes decoded Unicode and empty strings as actual database rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ImportsLargeUtf8Rows()
    {
        var database = new Database();
        await using var source = new MemoryStream(ArrowWideFixture.Stream(LargeUtf8Kind, ValidRows, "aé"u8.ToArray(), [0, 1, 1, PayloadEnd]));
        var version = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(Values).InsertArrowStreamAsync(source, new(source.Length, ValidRows, ValidRows), static (batch, row) => (string)batch.GetValue(row, 0)!, token);
            },
            CancellationToken.None);
        var rows = database.Current.Open(Values).Current.Rows;
        await Assert.That(database.Current.Version).IsEqualTo(version);
        await Assert.That(rows.Count).IsEqualTo(ValidRows);
        await Assert.That(rows["a"]).IsEqualTo("a");
        await Assert.That(rows[string.Empty]).IsEqualTo(string.Empty);
        await Assert.That(rows["é"]).IsEqualTo("é");
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects an out-of-range final offset without publishing a transaction.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidLargeUtf8OffsetsPreserveDatabase()
    {
        var database = new Database();
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Values).InsertAsync(["seed"], token);
            },
            CancellationToken.None);
        var before = database.Current;
        await using var source = new MemoryStream(ArrowWideFixture.Stream(LargeUtf8Kind, InvalidRows, "ab"u8.ToArray(), [0, 1, InvalidEnd]));
        await Assert.That(async () => await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(Values).InsertArrowStreamAsync(source, new(source.Length, InvalidRows, InvalidRows), static (batch, row) => (string)batch.GetValue(row, 0)!, token);
            },
            CancellationToken.None)).Throws<FormatException>();
        await Assert.That(database.Current).IsSameReferenceAs(before);
        var rows = database.Current.Open(Values).Current.Rows;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows["seed"]).IsEqualTo("seed");
        await Assert.That(source.CanRead).IsTrue();
    }
}
