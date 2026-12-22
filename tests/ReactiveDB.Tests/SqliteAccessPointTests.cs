// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks point reads against a full scan of SQLite table records.</summary>
public sealed class SqliteAccessPointTests
{
    /// <summary>UTF-16 little-endian fixture selector.</summary>
    private const int Utf16LittleEndian = 2;

    /// <summary>UTF-16 big-endian fixture selector.</summary>
    private const int Utf16BigEndian = 3;

    /// <summary>Number of records in each reference table.</summary>
    private const int ExpectedRows = 71;

    /// <summary>First row identifier beyond the fixture's positive range.</summary>
    private const long AfterLastRow = 71;

    /// <summary>Point reads match all records, including overflow and signed row identifiers.</summary>
    /// <param name="encoding">Fixture text encoding selector.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(Utf16LittleEndian)]
    [Arguments(Utf16BigEndian)]
    public async Task PointReadsMatchFullScan(int encoding)
    {
        var bytes = encoding switch
        {
            Utf16LittleEndian => SqliteFixtureData.Utf16Le(),
            Utf16BigEndian => SqliteFixtureData.Utf16Be(),
            _ => SqliteFixtureData.Utf8(),
        };
        await using var stream = new MemoryStream(bytes);
        await using var snapshot = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var rows = new List<SqliteRow>();
        await foreach (var row in snapshot.ReadTableAsync("sample", CancellationToken.None))
        {
            rows.Add(row);
        }

        await Assert.That(rows.Count).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0].RowId).IsEqualTo(long.MinValue);
        foreach (var expected in rows)
        {
            var actual = await snapshot.ReadRowAsync("SAMPLE", expected.RowId, CancellationToken.None);
            await Assert.That(actual).IsNotNull();
            await Assert.That(actual!.RowId).IsEqualTo(expected.RowId);
            await Assert.That(actual.Values.Count).IsEqualTo(expected.Values.Count);
            for (var index = 0; index < expected.Values.Count; index++)
            {
                if (expected.Values[index] is byte[] expectedBytes)
                {
                    await Assert.That(actual.Values[index] is byte[] actualBytes && actualBytes.SequenceEqual(expectedBytes)).IsTrue();
                }
                else
                {
                    await Assert.That(actual.Values[index]).IsEqualTo(expected.Values[index]);
                }
            }
        }

        foreach (var missing in new[] { long.MinValue + 1, -1L, 0L, AfterLastRow, long.MaxValue })
        {
            var actual = await snapshot.ReadRowAsync("sample", missing, CancellationToken.None);
            await Assert.That(actual).IsNull();
        }
    }
}
