// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Native;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Creates database files for checks of the interface.</summary>
internal static class DatabaseSamples
{
    /// <summary>Table of a .NET application.</summary>
    internal const string Orders = "orders";

    /// <summary>Orders stored by the application.</summary>
    private static readonly Order[] Rows = [new(1, "East", 12, ["a"]), new(2, "West", 8, null), new(3, "East", 10, null)];

    /// <summary>Definition used by the application.</summary>
    private static readonly TableDefinition<int, Order> OrderTable = new TableDefinition<int, Order>(Orders, static row => row.Id)
        .WithKeyColumn("id", static row => row.Id)
        .WithColumn("region", static row => row.Region);

    /// <summary>Creates a database whose table <c>items</c> grows by one row in every version.</summary>
    /// <param name="path">Path.</param>
    /// <param name="rows">Number of rows.</param>
    /// <returns>Completion after the file was closed.</returns>
    internal static async Task CreateAsync(string path, int rows)
    {
        await using var session = await SourceFactory.OpenDatabaseAsync(path, true, CancellationToken.None);
        _ = await SessionReader.TextAsync(session, "CREATE TABLE items(id INTEGER PRIMARY KEY, name VARCHAR)");
        for (var row = 1; row <= rows; row++)
        {
            _ = await SessionReader.TextAsync(session, $"INSERT INTO items VALUES ({row}, 'item {row}')");
        }
    }

    /// <summary>Creates a database as a .NET application would.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Completion after the file was closed.</returns>
    internal static async Task CreateApplicationAsync(string path)
    {
        var schema = new DatabaseSchema().Register(OrderTable, OrderJson.Default.OrderArray);
        await using var file = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
        _ = await file.WriteAsync(static async (transaction, token) => _ = await transaction.Create(OrderTable).InsertAsync(Rows, token), CancellationToken.None);
    }

    /// <summary>Overwrites a part of the newest entry of the change log.</summary>
    /// <param name="path">Path of a closed database.</param>
    internal static void Damage(string path)
    {
        var segments = Directory.GetFiles($"{path}.wal", "*.wal");
        Array.Sort(segments, StringComparer.Ordinal);
        var bytes = File.ReadAllBytes(segments[^1]);
        bytes[bytes.Length >> 1] ^= byte.MaxValue;
        File.WriteAllBytes(segments[^1], bytes);
    }
}
