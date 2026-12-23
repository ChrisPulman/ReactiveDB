// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text.Json.Serialization;

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal projection, durable imports and projection failure atomicity.</summary>
public sealed class ArrowScalarImportTests
{
    /// <summary>Maximum supported SQL decimal precision.</summary>
    private const int Precision = 38;

    /// <summary>Fractional digits retained by the import projector.</summary>
    private const int Scale = 2;

    /// <summary>Decimal256 storage width used to exercise a checked projection overflow.</summary>
    private const int WideBits = 256;

    /// <summary>Standard decimal storage width.</summary>
    private const int StandardBits = 128;

    /// <summary>Number of rows before projection rejects the final coefficient.</summary>
    private const int RowCount = 2;

    /// <summary>A coefficient beyond CLR decimal precision but within SQL DECIMAL.</summary>
    private const string Coefficient = "12345678901234567890123456789012345678";

    /// <summary>Text persisted without losing the coefficient or scale.</summary>
    private const string Amount = "123456789012345678901234567890123456.78";

    /// <summary>Typed rows retain invariant exact decimal text and expose SQL decimal values.</summary>
    private static readonly TableDefinition<string, string> Values = new TableDefinition<string, string>("amounts", static value => value)
        .WithColumn("amount", static value => ExactDecimal.Parse(value));

    /// <summary>Imports a full precision managed IPC value and queries it after reopening storage.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PersistsFullPrecisionDecimalProjection()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "amounts.dbrx");
            var schema = new DatabaseSchema().Register(Values, ArrowScalarImportJsonContext.Default.StringArray);
            await using var stream = await CreateStreamAsync([BigInteger.Parse(Coefficient, CultureInfo.InvariantCulture)], Precision);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                _ = await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Create(Values).InsertArrowStreamAsync(stream, new(stream.Length, 1, 1), Project, token);
                    },
                    CancellationToken.None);
                await Assert.That(database.Current.Open(Values).Current.Rows[Amount]).IsEqualTo(Amount);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Open(Values).Current.Rows.Count).IsEqualTo(1);
            var result = await reopened.Current.QuerySql("SELECT amount FROM amounts", CancellationToken.None).SingleAsync();
            await Assert.That(result["amount"]).IsEqualTo(ExactDecimal.Parse(Amount));
            await Assert.That(stream.CanRead).IsTrue();
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Rejects a late Decimal256 coefficient overflow without publishing or persisting prior projected rows.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CheckedCoefficientOverflowRollsBackImport()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "overflow.dbrx");
            var schema = new DatabaseSchema().Register(Values, ArrowScalarImportJsonContext.Default.StringArray);
            long version;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                version = await database.WriteAsync(
                    static async (transaction, token) => { _ = await transaction.Create(Values).InsertAsync(["0.00"], token); },
                    CancellationToken.None);
                var before = database.Current;
                var overflow = (BigInteger)Int128.MaxValue + BigInteger.One;
                await using var stream = await CreateStreamAsync([BigInteger.Parse(Coefficient, CultureInfo.InvariantCulture), overflow], Precision + 1, WideBits);
                var projected = 0;
                await Assert.That(async () => await database.WriteAsync(
                    async (transaction, token) =>
                    {
                        _ = await transaction.Open(Values).InsertArrowStreamAsync(
                            stream,
                            new(stream.Length, RowCount, RowCount),
                            (batch, row) =>
                            {
                                var value = Project(batch, row);
                                projected++;
                                return value;
                            },
                            token);
                    },
                    CancellationToken.None)).Throws<OverflowException>();
                await Assert.That(projected).IsEqualTo(1);
                await Assert.That(database.Current).IsSameReferenceAs(before);
                await Assert.That(stream.CanRead).IsTrue();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            var rows = reopened.Current.Open(Values).Current.Rows;
            await Assert.That(rows.Count).IsEqualTo(1);
            await Assert.That(rows["0.00"]).IsEqualTo("0.00");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Projects the unscaled Arrow integer directly into an exact SQL decimal.</summary>
    /// <param name="batch">Decoded managed record batch.</param>
    /// <param name="row">Row within the batch.</param>
    /// <returns>Invariant text retaining the full coefficient and scale.</returns>
    private static string Project(ArrowManagedBatch batch, int row)
    {
        var value = (ArrowDecimalValue)batch.GetValue(row, 0)!;
        return new ExactDecimal(checked((Int128)value.Coefficient), value.Scale).ToString();
    }

    /// <summary>Writes explicit decimal metadata and coefficients through the public managed IPC writer.</summary>
    /// <param name="coefficients">Unscaled integers.</param>
    /// <param name="precision">Declared decimal precision.</param>
    /// <param name="bitWidth">Declared decimal storage width.</param>
    /// <returns>An open stream rewound for ingestion.</returns>
    private static async Task<MemoryStream> CreateStreamAsync(BigInteger[] coefficients, int precision, int bitWidth = StandardBits)
    {
        var rows = new IReadOnlyDictionary<string, object?>[coefficients.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { ["amount"] = new ArrowDecimalValue(coefficients[index], Scale) };
        }

        var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(
            rows.ToAsyncEnumerable(),
            new Dictionary<string, Type> { ["amount"] = typeof(ArrowDecimalValue) },
            new Dictionary<string, ArrowDecimalType> { ["amount"] = new(precision, Scale, bitWidth) },
            stream,
            CancellationToken.None);
        stream.Position = 0;
        return stream;
    }
}

/// <summary>Generated serialization metadata for exact decimal text rows.</summary>
[JsonSerializable(typeof(string[]))]
internal sealed partial class ArrowScalarImportJsonContext : JsonSerializerContext;
