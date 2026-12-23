// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks general unions beyond one-byte branch-index encoding.</summary>
public sealed class AvroUnionWideTests
{
    /// <summary>The union field name.</summary>
    private const string Choice = "choice";

    /// <summary>The number of distinct named fixed branches.</summary>
    private const int BranchCount = 70;

    /// <summary>The first branch requiring multiple zigzag-varint bytes.</summary>
    private const int WideIndex = 64;

    /// <summary>The container synchronization marker length.</summary>
    private const int SyncBytes = 16;

    /// <summary>The independently expected encoded data length.</summary>
    private const int PayloadBytes = 8;

    /// <summary>Records per block so the exact expected union bytes form one payload.</summary>
    private const int Records = 3;

    /// <summary>First, boundary and last named branches preserve tags and use unrestricted Avro long indexes.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideNamedUnionPreservesIndexesAndWireBytes()
    {
        var schema = CreateSchema();
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, schema, Rows(), false, Records, CancellationToken.None);
        var encoded = stream.ToArray();
        await Assert.That(Convert.ToHexString(encoded.AsSpan(encoded.Length - SyncBytes - PayloadBytes, PayloadBytes)))
            .IsEqualTo("00118001228A0133");
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Records);
        int[] indexes = [0, WideIndex, BranchCount - 1];
        string[] payloads = ["11", "22", "33"];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index][Choice]).IsTypeOf<AvroUnion>();
            var union = (AvroUnion)rows[index][Choice]!;
            await Assert.That(union.BranchIndex).IsEqualTo(indexes[index]);
            await Assert.That(union.Value).IsTypeOf<byte[]>();
            await Assert.That(Convert.ToHexString((byte[])union.Value!)).IsEqualTo(payloads[index]);
        }
    }

    /// <summary>Creates distinct named fixed branches without duplicate primitive schemas.</summary>
    /// <returns>The record schema.</returns>
    private static string CreateSchema()
    {
        var schema = new StringBuilder("{\"type\":\"record\",\"name\":\"Wide\",\"fields\":[{\"name\":\"choice\",\"type\":[");
        for (var index = 0; index < BranchCount; index++)
        {
            if (index != 0)
            {
                _ = schema.Append(',');
            }

            _ = schema.Append("{\"type\":\"fixed\",\"name\":\"Branch")
                .Append(index.ToString(CultureInfo.InvariantCulture)).Append("\",\"size\":1}");
        }

        return schema.Append("]}]}").ToString();
    }

    /// <summary>Produces first, varint-boundary and last tagged branch values.</summary>
    /// <returns>The input records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { [Choice] = new AvroUnion(0, Convert.FromHexString("11")) };
        yield return new Dictionary<string, object?> { [Choice] = new AvroUnion(WideIndex, Convert.FromHexString("22")) };
        yield return new Dictionary<string, object?> { [Choice] = new AvroUnion(BranchCount - 1, Convert.FromHexString("33")) };
    }
}
