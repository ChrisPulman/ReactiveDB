// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks logical mapping within explicitly tagged multi-branch Avro unions.</summary>
public sealed class AvroUnionLogicalTests
{
    /// <summary>Record union branches use distinct physical types.</summary>
    private const string Schema = """
        {"type":"record","name":"LogicalUnion","fields":[{"name":"v","type":["null",
        {"type":"int","logicalType":"date"},{"type":"long","logicalType":"time-micros"},
        {"type":"string","logicalType":"uuid"},{"type":"bytes","logicalType":"decimal","precision":8,"scale":2}]}]}
        """;

    /// <summary>Single record per compressed block.</summary>
    private const int BlockSize = 1;

    /// <summary>Preserves tags while switching between logical and physical payload representations.</summary>
    /// <param name="branch">Zero-based selected branch.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task LogicalAndPhysicalModesPreserveTags(int branch)
    {
        const int timeBranch = 2;
        const int uuidBranch = 3;
        const int coefficient = -123;
        const int scale = 2;
        const string uuid = "12345678-1234-5678-9abc-def012345678";
        object? logical = branch switch
        {
            0 => null,
            1 => DateOnly.FromDayNumber(DateOnly.Parse("1970-01-02", System.Globalization.CultureInfo.InvariantCulture).DayNumber),
            timeBranch => TimeOnly.Parse("00:00:00.000001", System.Globalization.CultureInfo.InvariantCulture),
            uuidBranch => Guid.Parse(uuid),
            _ => new AvroDecimal(coefficient, scale),
        };
        var tagged = new AvroUnion(branch, logical);
        IReadOnlyDictionary<string, object?>[] records = [new Dictionary<string, object?> { ["v"] = tagged }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteLogicalAsync(stream, Schema, records.ToAsyncEnumerable(), AvroCodec.None, BlockSize, CancellationToken.None);
        stream.Position = 0;
        var mapped = await AvroFile.ReadLogicalAsync(stream, CancellationToken.None).SingleAsync();
        await Assert.That(mapped["v"]).IsEqualTo((object)tagged);
        stream.Position = 0;
        var raw = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync();
        var physical = (AvroUnion)raw["v"]!;
        await Assert.That(physical.BranchIndex).IsEqualTo(branch);
        await VerifyPhysicalAsync(physical);

        await using var copied = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] physicalRows = [raw];
        await AvroFile.WriteAsync(copied, Schema, physicalRows.ToAsyncEnumerable(), CancellationToken.None);
        copied.Position = 0;
        var remapped = await AvroFile.ReadLogicalAsync(copied, CancellationToken.None).SingleAsync();
        await Assert.That(remapped["v"]).IsEqualTo((object)tagged);
    }

    /// <summary>Checks raw physical payloads for the selected logical branch.</summary>
    /// <param name="physical">Decoded tagged physical value.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyPhysicalAsync(AvroUnion physical)
    {
        const int timeBranch = 2;
        const int uuidBranch = 3;
        switch (physical.BranchIndex)
        {
            case 0:
            {
                await Assert.That(physical.Value).IsNull();
                break;
            }

            case 1:
            {
                await Assert.That(physical.Value).IsEqualTo(1);
                break;
            }

            case timeBranch:
            {
                await Assert.That(physical.Value).IsEqualTo(1L);
                break;
            }

            case uuidBranch:
            {
                await Assert.That(physical.Value).IsEqualTo("12345678-1234-5678-9abc-def012345678");
                break;
            }

            default:
            {
                await Assert.That(Convert.ToHexString((byte[])physical.Value!)).IsEqualTo("85");
                break;
            }
        }
    }
}
