// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schema-aware decoding against a genuine SQLite ALTER TABLE fixture.</summary>
public sealed class SqliteAlterTests
{
    /// <summary>The table in the reference database.</summary>
    private const string TableName = "measurements";

    /// <summary>The row written before ALTER TABLE.</summary>
    private const long OriginalId = 42L;

    /// <summary>The row written after ALTER TABLE.</summary>
    private const long AddedId = 43L;

    /// <summary>The integer-backed REAL value.</summary>
    private const double OriginalTemperature = 3D;

    /// <summary>The floating point REAL value.</summary>
    private const double AddedTemperature = 2.25D;

    /// <summary>The number of reference rows.</summary>
    private const int ExpectedRows = 2;

    /// <summary>
    /// A standalone database generated offline with Windows winsqlite3 and 512-byte pages.
    /// SQL: CREATE TABLE measurements(id INTEGER PRIMARY KEY, temp REAL, note TEXT);
    /// INSERT INTO measurements VALUES(42,3,NULL);
    /// ALTER TABLE measurements ADD COLUMN sensor TEXT DEFAULT 'old';
    /// INSERT INTO measurements VALUES(43,2.25,'now',NULL);
    /// No native SQLite runtime is required to read this embedded fixture.
    /// </summary>
    private const string FixtureBase64 = "U1FMaXRlIGZvcm1hdCAzAAIAAQEAQCAgAAAABAAAAAIAAAAAAAAAAAAAAAIAAAAEAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAC6VzA0AAAABAXYAAXYAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACBBwEHFyUlAYFRdGFibGVtZWFzdXJlbWVudHNtZWFzdXJlbWVudHMCQ1JFQVRFIFRBQkxFIG1lYXN1cmVtZW50cyhpZCBJTlRFR0VSIFBSSU1BUlkgS0VZLCB0ZW1wIFJFQUwsIG5vdGUgVEVYVCwgc2Vuc29yIFRFWFQgREVGQVVMVCAnb2xkJykNAAAAAgHnAAH5AecAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAECsFAAcTAEACAAAAAAAAbm93BSoEAAEAAw==";

    /// <summary>Restores omitted defaults, preserves explicit NULL, and applies REAL affinity and rowid aliases.</summary>
    /// <returns>The asynchronous test operation.</returns>
    [Test]
    public async Task AlteredTableRestoresLogicalValues()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(FixtureBase64));
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in snapshot.ReadNamedRowsAsync(TableName, CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(OriginalId);
        await Assert.That(rows[0]["temp"]).IsTypeOf<double>();
        await Assert.That(rows[0]["temp"]).IsEqualTo(OriginalTemperature);
        await Assert.That(rows[0]["note"]).IsNull();
        await Assert.That(rows[0]["sensor"]).IsEqualTo("old");
        await Assert.That(rows[1]["id"]).IsEqualTo(AddedId);
        await Assert.That(rows[1]["temp"]).IsTypeOf<double>();
        await Assert.That(rows[1]["temp"]).IsEqualTo(AddedTemperature);
        await Assert.That(rows[1]["note"]).IsEqualTo("now");
        await Assert.That(rows[1]["sensor"]).IsNull();
    }
}
