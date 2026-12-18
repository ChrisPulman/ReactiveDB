// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.StorageExchange;

/// <summary>Typed table binding shared by the writer and reader.</summary>
internal static class ReadingTable
{
    /// <summary>Gets the typed table with SQL column bindings.</summary>
    internal static TableDefinition<int, Reading> Definition { get; } = new TableDefinition<int, Reading>("readings", static row => row.Id)
        .WithKeyColumn("id", static row => row.Id)
        .WithColumn("sensor", static row => row.Sensor)
        .WithColumn("value", static row => row.Value)
        .WithColumn("ratio", static row => row.Ratio)
        .WithColumn("at", static row => row.At)
        .WithColumn("tags", static row => row.Tags);

    /// <summary>Gets the recovery schema registering the typed table with source-generated metadata.</summary>
    internal static DatabaseSchema Schema { get; } = new DatabaseSchema().Register(Definition, ExchangeJsonContext.Default.ReadingArray);
}
