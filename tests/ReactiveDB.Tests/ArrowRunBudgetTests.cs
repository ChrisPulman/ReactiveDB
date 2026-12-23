// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative run-end encoded row and cell budgets.</summary>
public sealed class ArrowRunBudgetTests
{
    /// <summary>The encoded column name.</summary>
    private const string Value = "value";

    /// <summary>The writer's maximum number of rows per batch.</summary>
    private const int BatchRows = 4096;

    /// <summary>The first run ends halfway through the first batch.</summary>
    private const int FirstRunRows = BatchRows / 2;

    /// <summary>Number of rows in the second batch.</summary>
    private const int TailRows = 4;

    /// <summary>The total number of rows, spanning two batches.</summary>
    private const int Rows = BatchRows + TailRows;

    /// <summary>The final non-null run starts two rows into the second batch.</summary>
    private const int LastRunStart = BatchRows + (TailRows / 2);

    /// <summary>Each batch contains two runs, including the null run split between batches.</summary>
    private const int Runs = 4;

    /// <summary>Each run has one run-end cell and one value cell.</summary>
    private const int CellsPerRun = 2;

    /// <summary>The total parent, run-end and value cells across both batches.</summary>
    private const int Cells = Rows + (Runs * CellsPerRun);

    /// <summary>Accepts exactly the logical rows and physical child cells in both formats.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AcceptsExactCumulativeBudgets(bool file)
    {
        var bytes = await CreateFixtureAsync(file);
        var limits = new ArrowReadLimits(bytes.Length, Rows, Cells);
        await using var input = new MemoryStream(bytes);
        var batches = file
            ? ArrowIpc.ReadFileBatchesAsync(input, limits, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None);
        await using (var iterator = batches.GetAsyncEnumerator())
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(iterator.Current.Length).IsEqualTo(BatchRows);
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
            await Assert.That(iterator.Current.Length).IsEqualTo(Rows - BatchRows);
            await Assert.That(await iterator.MoveNextAsync()).IsFalse();
        }

        input.Position = 0;
        var records = file
            ? ArrowIpc.ReadFileAsync(input, limits, CancellationToken.None)
            : ArrowIpc.ReadStreamAsync(input, limits, CancellationToken.None);
        var actual = await records.ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(Rows);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index][Value]).IsEqualTo(ExpectedValue(index));
        }
    }

    /// <summary>Rejects a one-unit shortfall when the second batch is encountered.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <param name="rows">Allowed logical rows.</param>
    /// <param name="cells">Allowed parent and child cells.</param>
    /// <returns>The assertion task.</returns>
    [Test]
    [Arguments(false, Rows - 1, Cells)]
    [Arguments(false, Rows, Cells - 1)]
    [Arguments(true, Rows - 1, Cells)]
    [Arguments(true, Rows, Cells - 1)]
    public async Task RejectsShortCumulativeBudgets(bool file, int rows, int cells)
    {
        var bytes = await CreateFixtureAsync(file);
        await using var input = new MemoryStream(bytes);
        var limits = new ArrowReadLimits(bytes.Length, rows, cells);
        var batches = file
            ? ArrowIpc.ReadFileBatchesAsync(input, limits, CancellationToken.None)
            : ArrowIpc.ReadBatchesAsync(input, limits, CancellationToken.None);
        await using var iterator = batches.GetAsyncEnumerator();
        await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        await Assert.That(iterator.Current.Length).IsEqualTo(BatchRows);
        await Assert.That(async () => await iterator.MoveNextAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Writes repeated string and null values whose runs cross a batch boundary.</summary>
    /// <param name="file">Whether to use file framing.</param>
    /// <returns>The encoded fixture.</returns>
    private static async Task<byte[]> CreateFixtureAsync(bool file)
    {
        var rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = new Dictionary<string, object?> { [Value] = ExpectedValue(index) };
        }

        var schema = new Dictionary<string, ArrowNestedType> { [Value] = ArrowNestedType.RunEndEncoded(ArrowNestedType.Scalar(typeof(string))) };
        await using var output = new MemoryStream();
        if (file)
        {
            await ArrowIpc.WriteNestedFileAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }
        else
        {
            await ArrowIpc.WriteNestedStreamAsync(rows.ToAsyncEnumerable(), schema, output, CancellationToken.None);
        }

        return output.ToArray();
    }

    /// <summary>Gets a logical value at the given row.</summary>
    /// <param name="index">Zero-based row index.</param>
    /// <returns>The expected string or null.</returns>
    private static string? ExpectedValue(int index)
    {
        if (index < FirstRunRows)
        {
            return "first";
        }

        return index < LastRunStart ? null : "last";
    }
}
