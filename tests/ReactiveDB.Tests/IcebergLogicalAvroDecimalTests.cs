// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks exact logical decimal equality across encoded Avro data and delete files.</summary>
public sealed class IcebergLogicalAvroDecimalTests
{
    /// <summary>Data identifier column.</summary>
    private const string Id = "id";

    /// <summary>Renamed equality identifier column.</summary>
    private const string OldId = "old_id";

    /// <summary>Data decimal scale.</summary>
    private const int DataScale = 2;

    /// <summary>Checks signed high precision decimal deletes without losing neighboring or null values.</summary>
    /// <param name="deleteScale">Decimal scale declared by the equality delete schema.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2)]
    [Arguments(3)]
    public async Task DeletesExactHighPrecisionDecimals(int deleteScale)
    {
        const int radix = 10;
        const int survivorCount = 2;
        var coefficient = BigInteger.Parse("-12345678901234567890123456789012345678", CultureInfo.InvariantCulture);
        if (deleteScale > DataScale)
        {
            coefficient /= radix;
        }

        var neighbor = coefficient + BigInteger.One;
        IReadOnlyDictionary<string, object?>[] dataRows =
        [
            new Dictionary<string, object?> { [Id] = Bytes(coefficient) },
            new Dictionary<string, object?> { [Id] = Bytes(coefficient) },
            new Dictionary<string, object?> { [Id] = Bytes(neighbor) },
            new Dictionary<string, object?> { [Id] = null },
        ];
        var deleteCoefficient = coefficient * BigInteger.Pow(radix, deleteScale - DataScale);
        IReadOnlyDictionary<string, object?>[] keyRows =
        [
            new Dictionary<string, object?> { [OldId] = Bytes(deleteCoefficient) },
        ];
        var files = await IcebergEqualityFixture.CreateAsync();
        files["data"] = await EncodeAsync(Id, DataScale, dataRows);
        files["keys"] = await EncodeAsync(OldId, deleteScale, keyRows);

        var rows = await IcebergEqualityFixture.ReadAsync(files).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(survivorCount);
        await Assert.That(rows[0][Id]).IsEqualTo(new AvroDecimal(neighbor, DataScale));
        await Assert.That(rows[1][Id]).IsNull();
    }

    /// <summary>Encodes the signed big-endian Avro decimal physical representation.</summary>
    /// <param name="coefficient">Unscaled decimal value.</param>
    /// <returns>Signed big-endian bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static byte[] Bytes(BigInteger coefficient) => coefficient.ToByteArray(isUnsigned: false, isBigEndian: true);

    /// <summary>Creates an Avro object container carrying nullable decimal records.</summary>
    /// <param name="field">Record field name.</param>
    /// <param name="scale">Logical decimal scale.</param>
    /// <param name="rows">Records with physical decimal byte values.</param>
    /// <returns>Encoded object-container bytes.</returns>
    private static async Task<byte[]> EncodeAsync(string field, int scale, IReadOnlyDictionary<string, object?>[] rows)
    {
        var schema = $$"""
            {"type":"record","name":"decimal_row","fields":[{"name":"{{field}}","type":["null",{"type":"bytes","logicalType":"decimal","precision":38,"scale":{{scale}}}]}]}
            """;
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, rows.ToAsyncEnumerable(), AvroCodec.None, CancellationToken.None);
        return output.ToArray();
    }
}
