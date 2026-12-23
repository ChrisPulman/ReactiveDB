// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks empty physical projections and schema failures before row windows are applied.</summary>
public sealed class OrcFieldEmptyTests
{
    /// <summary>Physical structure type.</summary>
    private const int StructKind = 12;

    /// <summary>Physical integer type.</summary>
    private const int IntKind = 3;

    /// <summary>Three logical rows.</summary>
    private const int RowCount = 3;

    /// <summary>Second child type ordinal.</summary>
    private const int Second = 2;

    /// <summary>An empty path list retains row cardinality without decoding unselected scalar streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroFieldsRetainRowsAsync()
    {
        await using var stream = OrcFixture.Single(IntKind, RowCount, [0xff]);
        var options = new OrcReadOptions { FieldPaths = [] };
        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(0);
        }

        stream.Position = 0;
        var seen = 0;
        await foreach (var batch in OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None))
        {
            seen += batch.RowCount;
        }

        await Assert.That(seen).IsEqualTo(RowCount);
    }

    /// <summary>A zero-row zero-field file produces no data rows or batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroRowsAndFieldsAreEmptyAsync()
    {
        await using var stream = OrcFixture.Create(0, [(StructKind, [], [])], [], [(0, 0)]);
        var options = new OrcReadOptions { FieldPaths = [] };
        var rows = await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        stream.Position = 0;
        var batches = await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(0);
    }

    /// <summary>Missing root paths are validated even when the file or selected row window is empty.</summary>
    /// <param name="limit">Optional zero row limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments(0L)]
    public async Task MissingRootIsRejectedBeforeEmptyWindowAsync(long? limit)
    {
        await using var stream = OrcFixture.Create(0, [(StructKind, [], [])], [], [(0, 0)]);
        var options = new OrcReadOptions { FieldPaths = [["missing"]], Limit = limit };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
        stream.Position = 0;
        await Assert.That(async () => await OrcFile.ReadBatchesAsync(stream, options, CancellationToken.None).ToArrayAsync()).Throws<KeyNotFoundException>();
    }

    /// <summary>Duplicate physical field names in a traversed nested structure fail before row decoding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateTraversedNamesAreRejectedAsync()
    {
        const int third = 3;
        await using var stream = OrcFixture.Create(
            0,
            [(StructKind, [1], ["nested"]), (StructKind, [Second, third], ["x", "x"]), (IntKind, [], []), (IntKind, [], [])],
            [],
            [(0, 0), (0, 0), (0, 0), (0, 0)]);
        var options = new OrcReadOptions { FieldPaths = [["nested", "x"]], Limit = 0 };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
