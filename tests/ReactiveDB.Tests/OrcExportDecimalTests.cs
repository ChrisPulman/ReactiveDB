// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact ORC decimal export and validation.</summary>
public sealed class OrcExportDecimalTests
{
    /// <summary>Field name used in the test schema.</summary>
    private const string ColumnName = "amount";

    /// <summary>Maximum decimal precision.</summary>
    private const int MaximumPrecision = 38;

    /// <summary>Scale used by the round-trip fixture.</summary>
    private const int Scale = 2;

    /// <summary>Rows per stripe in the boundary fixture.</summary>
    private const int StripeRows = 3;

    /// <summary>Round trips signed 38-digit values, varint boundaries, zero and null across stripes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalBoundariesRoundTrip()
    {
        var maximum = BigInteger.Parse("99999999999999999999999999999999999999", CultureInfo.InvariantCulture);
        BigInteger[] values = [maximum, -maximum, 0, 63, -64, 64, -65, 8191, -8192, 8192, -8193];
        var input = new object?[values.Length + 1][];
        for (var i = 0; i < values.Length; i++)
        {
            input[i] = [new OrcDecimal(values[i], Scale)];
        }

        input[^1] = [null];
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Decimal) { Precision = MaximumPrecision, Scale = Scale }];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, input.ToAsyncEnumerable(), StripeRows, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)input.Length);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(input.Length);
        for (var i = 0; i < values.Length; i++)
        {
            await Assert.That(rows[i][ColumnName]).IsEqualTo(new OrcDecimal(values[i], Scale));
        }

        await Assert.That(rows[^1][ColumnName]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Checks independent ZigZag bytes around the one-byte varint boundary.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesSignedVarintBytes()
    {
        const int boundary = 64;
        const int beyondNegative = -65;
        object?[][] rows =
        [
            [new OrcDecimal(BigInteger.Zero, 0)],
            [new OrcDecimal(boundary - 1, 0)],
            [new OrcDecimal(-boundary, 0)],
            [new OrcDecimal(boundary, 0)],
            [new OrcDecimal(beyondNegative, 0)],
        ];
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Decimal)];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), CancellationToken.None);
        var bytes = stream.ToArray();
        var expected = Convert.FromHexString("007E7F80018101");
        await Assert.That(bytes.AsSpan().IndexOf(expected) >= 0).IsTrue();
    }

    /// <summary>Rejects decimal values that do not match the declared precision and scale.</summary>
    /// <param name="unscaled">Unscaled decimal value.</param>
    /// <param name="scale">Value scale.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1000", 2)]
    [Arguments("-1000", 2)]
    [Arguments("1", 1)]
    [Arguments("0", 0)]
    public async Task InvalidDecimalValue(string unscaled, int scale)
    {
        const int precision = 3;
        var value = new OrcDecimal(BigInteger.Parse(unscaled, CultureInfo.InvariantCulture), scale);
        object?[][] rows = [[value]];
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Decimal) { Precision = precision, Scale = Scale }];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Does not implicitly convert a CLR decimal to an ORC decimal.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsWrongClrType()
    {
        object?[][] rows = [[1M]];
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Decimal)];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects unsupported decimal precision and scale declarations.</summary>
    /// <param name="precision">Schema precision.</param>
    /// <param name="scale">Schema scale.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 0)]
    [Arguments(-1, 0)]
    [Arguments(39, 0)]
    [Arguments(3, -1)]
    [Arguments(3, 4)]
    public async Task InvalidDecimalSchema(int precision, int scale)
    {
        OrcColumn[] columns = [new(ColumnName, OrcColumnKind.Decimal) { Precision = precision, Scale = scale }];
        object?[][] rows = [];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(stream, columns, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<ArgumentException>();
    }
}
