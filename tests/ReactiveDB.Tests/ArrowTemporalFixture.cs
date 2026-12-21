// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Constructs one temporal cell independently of the production writer.</summary>
internal static class ArrowTemporalFixture
{
    /// <summary>Decodes an explicitly encoded temporal value.</summary>
    /// <param name="kind">IPC type tag.</param>
    /// <param name="unit">Optional unit.</param>
    /// <param name="width">Time bit width.</param>
    /// <param name="zone">Timestamp zone.</param>
    /// <param name="data">Physical value bytes.</param>
    /// <returns>The decoded cell.</returns>
    internal static async Task<object?> ReadAsync(byte kind, short? unit, int? width, string? zone, byte[] data)
    {
        const int typeField = 3;
        var field = Field("v", kind, false);
        var type = (SortedDictionary<int, object>)field[typeField];
        if (unit.HasValue)
        {
            type.Add(0, unit.Value);
        }

        if (width.HasValue)
        {
            type.Add(1, width.Value);
        }

        if (zone is not null)
        {
            type.Add(1, zone);
        }

        var body = new byte[sizeof(long)];
        data.CopyTo(body, 0);
        var batch = Batch(1, [1, 0], [0, 0, 0, data.Length]);
        await using var input = new MemoryStream([.. SchemaFrame(field), .. BatchFrame(batch, body)]);
        var rows = await ArrowIpcTests.ReadAllAsync(input, CancellationToken.None);
        return rows[0]["v"];
    }
}
