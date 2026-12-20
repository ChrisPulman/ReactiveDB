// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ownership and lookup semantics of streaming result rows.</summary>
public sealed class SqlNarrowRowTests
{
    /// <summary>Checks both column positions and a present null after the stream finishes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RetainedRows()
    {
        const int pair = 2;
        const string missing = "missing";
        var rows = await new Database().Current.QuerySql(
            "SELECT i AS id, NULL AS reading FROM range(2) r(i)",
            CancellationToken.None).ToArrayAsync();
        var first = rows[0];
        await Assert.That(first.Count).IsEqualTo(pair);
        await Assert.That(first["ID"]).IsEqualTo(0L);
        await Assert.That(rows[1]["id"]).IsEqualTo(1L);
        await Assert.That(first["READING"]).IsNull();
        await Assert.That(first.ContainsKey("Reading")).IsTrue();
        await Assert.That(first.TryGetValue("Id", out var id)).IsTrue();
        await Assert.That(id).IsEqualTo(0L);
        await Assert.That(first.TryGetValue("reading", out var reading)).IsTrue();
        await Assert.That(reading).IsNull();
        await Assert.That(first.TryGetValue(missing, out var absent)).IsFalse();
        await Assert.That(absent).IsNull();
        await Assert.That(() => first[missing]).Throws<KeyNotFoundException>();
        await Assert.That(string.Join(",", first.Keys)).IsEqualTo("id,reading");
        await Assert.That(string.Join(",", first.Values)).IsEqualTo("0,");
        var count = 0;
        foreach (var item in (System.Collections.IEnumerable)first)
        {
            var entry = (KeyValuePair<string, object?>)item;
            await Assert.That(entry.Value).IsEqualTo(first[entry.Key]);
            count++;
        }

        await Assert.That(count).IsEqualTo(pair);
    }

    /// <summary>Verifies single-column results and set conversions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task SingleColumn()
    {
        const string key = "sensor";
        var projector = new SqlRowProjector<int>([key], new(StringComparer.OrdinalIgnoreCase) { [key] = static i => i });
        var row = projector.ProjectScan(1, null);
        await Assert.That(row.Count).IsEqualTo(1);
        await Assert.That(string.Join(",", row.Values)).IsEqualTo("1");
        var converted = projector.ProjectScan(1, [static value => (long)(int)value]);
        await Assert.That(converted[key]).IsEqualTo(1L);
    }
}
