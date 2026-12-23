// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks indexed Avro projection argument validation and exact names.</summary>
public sealed class AvroColumnArgumentTests
{
    /// <summary>Existing top-level column name.</summary>
    private const string Id = "id";

    /// <summary>Number of records in the fixture.</summary>
    private const long RecordCount = 5;

    /// <summary>Physical full-scan overload without a token.</summary>
    private const int Full = 0;

    /// <summary>Physical full-scan overload with a token.</summary>
    private const int FullToken = 1;

    /// <summary>Logical full-scan overload.</summary>
    private const int FullLogical = 2;

    /// <summary>Physical range overload without a token.</summary>
    private const int Range = 3;

    /// <summary>Physical range overload with a token.</summary>
    private const int RangeToken = 4;

    /// <summary>Logical range overload.</summary>
    private const int RangeLogical = 5;

    /// <summary>Rejects null inputs and null column elements at the API boundary.</summary>
    /// <param name="mode">Projection overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Full)]
    [Arguments(FullToken)]
    [Arguments(FullLogical)]
    [Arguments(Range)]
    [Arguments(RangeToken)]
    [Arguments(RangeLogical)]
    public async Task RejectsNullArgumentsSynchronously(int mode)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(() => Scan(null!, index, mode, 0, 0, [Id])).Throws<ArgumentNullException>();
        await Assert.That(() => Scan(source, null!, mode, 0, 0, [Id])).Throws<ArgumentNullException>();
        await Assert.That(() => Scan(source, index, mode, 0, 0, null!)).Throws<ArgumentNullException>();
        await Assert.That(() => Scan(source, index, mode, 0, 0, [null!])).Throws<ArgumentNullException>();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Rejects an empty selection, blank names and duplicate exact names immediately.</summary>
    /// <param name="mode">Projection overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Full)]
    [Arguments(FullToken)]
    [Arguments(FullLogical)]
    [Arguments(Range)]
    [Arguments(RangeToken)]
    [Arguments(RangeLogical)]
    public async Task RejectsMalformedSelectionsSynchronously(int mode)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        string[][] invalid = [[], [string.Empty], ["  "], [Id, Id]];
        foreach (var columns in invalid)
        {
            await Assert.That(() => Scan(source, index, mode, 0, 0, columns)).Throws<ArgumentException>();
        }
    }

    /// <summary>Unknown, differently cased and dotted names fail during enumeration, including an empty range.</summary>
    /// <param name="mode">Projection overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Full)]
    [Arguments(FullToken)]
    [Arguments(FullLogical)]
    [Arguments(Range)]
    [Arguments(RangeToken)]
    [Arguments(RangeLogical)]
    public async Task MissingAndCaseSensitiveNamesAreValidated(int mode)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        string[][] missing = [["missing"], ["ID"], ["id.child"], [Id, "ID"]];
        foreach (var columns in missing)
        {
            var query = Scan(source, index, mode, RecordCount, 0, columns);
            await Assert.That(async () => await query.ToArrayAsync()).Throws<ArgumentException>();
        }

        var known = Scan(source, index, mode, RecordCount, 0, [Id]);
        var rows = await known.ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(mode < Range ? (int)RecordCount : 0);
    }

    /// <summary>Rejects ranges outside the indexed row count, including arithmetic overflow.</summary>
    /// <param name="first">First row.</param>
    /// <param name="count">Requested row count.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1L, 0L)]
    [Arguments(0L, -1L)]
    [Arguments(RecordCount + 1, 0L)]
    [Arguments(RecordCount, 1L)]
    [Arguments(RecordCount - 1, 2L)]
    [Arguments(long.MaxValue, long.MaxValue)]
    public async Task InvalidRangesFailSynchronously(long first, long count)
    {
        await using var source = await AvroIndexFixture.OpenAsync();
        var index = await AvroFile.ReadIndexAsync(source, CancellationToken.None);
        await Assert.That(() => Scan(source, index, Range, first, count, [Id])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Scan(source, index, RangeToken, first, count, [Id])).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => Scan(source, index, RangeLogical, first, count, [Id])).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Invokes one public projection overload without enumerating it.</summary>
    /// <param name="source">Indexed file.</param>
    /// <param name="index">File index.</param>
    /// <param name="mode">Overload selector.</param>
    /// <param name="first">First record for range scans.</param>
    /// <param name="count">Count for range scans.</param>
    /// <param name="columns">Requested top-level names.</param>
    /// <returns>Unenumerated projection.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Unknown scan mode.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Scan(Stream source, AvroFileIndex index, int mode, long first, long count, IReadOnlyList<string> columns) => mode switch
    {
        Full => AvroFile.ReadColumnsAsync(source, index, columns),
        FullToken => AvroFile.ReadColumnsAsync(source, index, columns, CancellationToken.None),
        FullLogical => AvroFile.ReadColumnsLogicalAsync(source, index, columns, CancellationToken.None),
        Range => AvroFile.ReadRangeColumnsAsync(source, index, first, count, columns),
        RangeToken => AvroFile.ReadRangeColumnsAsync(source, index, first, count, columns, CancellationToken.None),
        RangeLogical => AvroFile.ReadRangeColumnsLogicalAsync(source, index, first, count, columns, CancellationToken.None),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}
