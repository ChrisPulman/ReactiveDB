// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unfiltered table reads against the configured server provider.</summary>
public sealed class ServerTableReadTests
{
    /// <summary>Shared read-only fixture table.</summary>
    private const string Table = "rx_events";

    /// <summary>Identifier column name.</summary>
    private const string Id = "id";

    /// <summary>Device column name.</summary>
    private const string Device = "device";

    /// <summary>Reading column name.</summary>
    private const string Reading = "reading";

    /// <summary>Second fixture identifier.</summary>
    private const int Second = 2;

    /// <summary>Third fixture identifier.</summary>
    private const int Third = 3;

    /// <summary>Fourth fixture identifier.</summary>
    private const int Fourth = 4;

    /// <summary>Fifth fixture identifier and expected row count.</summary>
    private const int Fifth = 5;

    /// <summary>First reading.</summary>
    private const int FirstReading = 10;

    /// <summary>Third reading.</summary>
    private const int ThirdReading = 30;

    /// <summary>Fourth reading.</summary>
    private const int FourthReading = 40;

    /// <summary>Final reading.</summary>
    private const int FifthReading = 50;

    /// <summary>SQL-like literal stored as ordinary device text.</summary>
    private const string Literal = "sensor' OR 1=1 --";

    /// <summary>Reads all rows without relying on provider encounter order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadTableReturnsTypedAndNullValues()
    {
        var fixture = await ServerFixture.OpenAsync();
        var rows = await fixture.ReadAsync(Table, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Fifth);
        var byId = new Dictionary<int, IReadOnlyDictionary<string, object?>>();
        foreach (var row in rows)
        {
            await Assert.That(row[Id]).IsTypeOf<int>();
            await Assert.That(row.ContainsKey("ID")).IsTrue();
            await Assert.That(byId.TryAdd((int)row[Id]!, row)).IsTrue();
        }

        await CheckRowAsync(byId[1], "alpha", FirstReading);
        await CheckRowAsync(byId[Second], "beta", null);
        await CheckRowAsync(byId[Third], "gamma", ThirdReading);
        await CheckRowAsync(byId[Fourth], "alpha", FourthReading);
        await CheckRowAsync(byId[Fifth], Literal, FifthReading);
    }

    /// <summary>Checks the provider value types and nullable reading.</summary>
    /// <param name="row">Detached provider row.</param>
    /// <param name="device">Expected device value.</param>
    /// <param name="reading">Expected reading or null.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckRowAsync(IReadOnlyDictionary<string, object?> row, string device, int? reading)
    {
        await Assert.That(row[Device]).IsTypeOf<string>();
        await Assert.That(row[Device]).IsEqualTo(device);
        if (reading is not { } value)
        {
            await Assert.That(row[Reading]).IsNull();
            return;
        }

        await Assert.That(row[Reading]).IsTypeOf<int>();
        await Assert.That(row[Reading]).IsEqualTo(value);
    }
}
