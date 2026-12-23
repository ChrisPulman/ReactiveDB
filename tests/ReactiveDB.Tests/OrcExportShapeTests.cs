// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact row shapes and nullable column values in ORC exports.</summary>
public sealed class OrcExportShapeTests
{
    /// <summary>Rejects incompatible CLR values instead of coercing them.</summary>
    /// <param name="kind">Declared column kind.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(OrcColumnKind.Boolean)]
    [Arguments(OrcColumnKind.Byte)]
    [Arguments(OrcColumnKind.Short)]
    [Arguments(OrcColumnKind.Int)]
    [Arguments(OrcColumnKind.Long)]
    [Arguments(OrcColumnKind.Float)]
    [Arguments(OrcColumnKind.Double)]
    [Arguments(OrcColumnKind.String)]
    [Arguments(OrcColumnKind.Binary)]
    [Arguments(OrcColumnKind.Timestamp)]
    [Arguments(OrcColumnKind.TimestampInstant)]
    [Arguments(OrcColumnKind.Decimal)]
    [Arguments(OrcColumnKind.Date)]
    public async Task WrongClrTypeIsRejected(OrcColumnKind kind)
    {
        OrcColumn[] columns = [new("v", kind)];
        object?[][] rows = [[new object()]];
        await using var output = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects null, too-short and too-long rows.</summary>
    /// <param name="scenario">Invalid row shape.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task InvalidRowShapeIsRejected(int scenario)
    {
        OrcColumn[] columns = [new("v", OrcColumnKind.Int)];
        object?[] row = scenario switch
        {
            0 => null!,
            1 => [],
            _ => [1, 1],
        };
        object?[][] rows = [row];
        await using var output = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Preserves all-null columns and distinct names differing only by case.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AllNullColumnsAndOrdinalNamesRoundTrip()
    {
        OrcColumn[] columns = [new("Value", OrcColumnKind.Int), new("value", OrcColumnKind.String), new("binary", OrcColumnKind.Binary)];
        object?[][] rows = [[null, null, null], [null, null, null]];
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), CancellationToken.None);
        await Assert.That(output.CanWrite).IsTrue();
        output.Position = 0;
        var recovered = await OrcFile.ReadAsync(output, CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        const int columnCount = 3;
        await Assert.That(recovered.Length).IsEqualTo(rowCount);
        foreach (var row in recovered)
        {
            await Assert.That(row.Count).IsEqualTo(columnCount);
            await Assert.That(row.ContainsKey("Value")).IsTrue();
            await Assert.That(row.ContainsKey("value")).IsTrue();
            foreach (var cell in row.Values)
            {
                await Assert.That(cell).IsNull();
            }
        }
    }
}
