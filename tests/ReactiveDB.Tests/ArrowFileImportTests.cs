// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks atomic publication from a seekable Arrow IPC file.</summary>
public sealed class ArrowFileImportTests
{
    /// <summary>First key.</summary>
    private const string First = "first";

    /// <summary>Last key.</summary>
    private const string Last = "last";

    /// <summary>Imports both projected rows in one version and keeps the file readable.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task PublishesOneVersion()
    {
        var table = new Table<string, string>(static value => value);
        await using var source = new MemoryStream();
        var limits = await WriteFileAsync(source);
        var version = await table.InsertArrowFileAsync(source, limits, Project, CancellationToken.None);
        await Assert.That(version).IsEqualTo(1L);
        await Assert.That(table.Version).IsEqualTo(version);
        await Assert.That(table.Current.Rows[First]).IsEqualTo(First);
        await Assert.That(table.Current.Rows[Last]).IsEqualTo(Last);
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>A conflict on the last row leaves the prior snapshot intact.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsLateDuplicate()
    {
        var table = new Table<string, string>(static value => value);
        _ = await table.InsertAsync([Last]);
        var before = table.Current;
        await using var source = new MemoryStream();
        var limits = await WriteFileAsync(source);
        await Assert.That(async () => await table.InsertArrowFileAsync(source, limits, Project, CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(table.Current).IsSameReferenceAs(before);
        await Assert.That(table.Current.Rows.ContainsKey(First)).IsFalse();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Writes a complete file and sets exact budgets for its single column.</summary>
    /// <param name="source">File storage.</param>
    /// <returns>Limits for the import.</returns>
    private static async Task<ArrowReadLimits> WriteFileAsync(MemoryStream source)
    {
        const int rows = 2;
        var batch = new ArrowManagedBatch([new("key", false, ArrowIpcField.Utf8Width, false, false)], [[First, Last]], 0, rows);
        _ = await ArrowIpc.WriteFileAsync(batch, source, CancellationToken.None);
        source.Position = 0;
        return new(source.Length, rows, rows);
    }

    /// <summary>Projects a required key from the current batch.</summary>
    /// <param name="batch">Decoded columns.</param>
    /// <param name="row">Row within the batch.</param>
    /// <returns>The primary key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Project(ArrowManagedBatch batch, int row) => (string)batch.GetValue(row, 0)!;
}
