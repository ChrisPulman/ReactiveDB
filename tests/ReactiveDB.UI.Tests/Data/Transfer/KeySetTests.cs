// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Tests.Data.Transfer;

/// <summary>Checks the memory of keys and row numbers during an import that leaves out rows.</summary>
public sealed class KeySetTests
{
    /// <summary>Keys that are far more than one of them could be kept for with this memory.</summary>
    private const int Keys = 1_000_000;

    /// <summary>Largest memory for a million whole numbers.</summary>
    private const long Bound = 4L * 1024 * 1024;

    /// <summary>Every kind of key is found again, and different keys are not confused.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RecognizesRepeatedKeys()
    {
        var keys = new KeySet();
        object[] values =
        [
            0, 1, -1, 63, 64, -64, -65, int.MaxValue, int.MinValue, long.MaxValue, long.MinValue, string.Empty, "a", "A", "a ", "\u00e4", decimal.One, 0D, DateOnly.MinValue, true, Guid.Empty,
        ];
        foreach (var value in values)
        {
            await Assert.That(keys.Add(value)).IsTrue();
        }

        foreach (var value in values)
        {
            await Assert.That(keys.Add(value)).IsFalse();
        }

        await Assert.That(keys.Add(1L)).IsFalse();
        await Assert.That(keys.Add(decimal.Parse("1.0", CultureInfo.InvariantCulture))).IsFalse();
    }

    /// <summary>A million numbers need far less memory than a million objects.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NumbersNeedLittleMemory()
    {
        var keys = new KeySet();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var number = 0; number < Keys; number++)
        {
            // The boxes are garbage at once, so only the memory of the set is counted.
            var start = GC.GetAllocatedBytesForCurrentThread();
            object key = number;
            before += GC.GetAllocatedBytesForCurrentThread() - start;
            _ = keys.Add(key);
        }

        await Assert.That(GC.GetAllocatedBytesForCurrentThread() - before).IsLessThan(Bound);
    }

    /// <summary>A row that the database refuses is named with its number in the file, after thousands of rows that were left out.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RefusedRowKeepsItsNumber()
    {
        const int rows = 6000;
        using var directory = new TemporaryDirectory();
        await using var session = SourceFactory.CreateMemory(1);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR); INSERT INTO items VALUES (5999, 'stored');", CancellationToken.None);
        var lines = new List<string>(rows) { "id,name" };
        for (var number = 1; number <= rows; number++)
        {
            // Every second row has no number.
            lines.Add(int.IsEvenInteger(number) ? "x,left out" : string.Create(CultureInfo.InvariantCulture, $"{number},kept"));
        }

        var raw = await ImportFiles.ReadAsync(directory, "items.csv", string.Join('\n', lines));
        var plan = await ImportFiles.PlanAsync(raw, session, new(CatalogKind.Table, "items"), ImportMode.Add);
        var error = await Assert.That(() => ImportFiles.RunAsync(plan with { SkipsErrors = true })).Throws<InputException>();
        await Assert.That(error!.Message).StartsWith("Row 5,999 has a key that is stored already.");
    }
}
