// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nested projection through ORC map values.</summary>
public sealed class OrcFieldMapTests
{
    /// <summary>ORC struct type kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC map type kind.</summary>
    private const int MapKind = 11;

    /// <summary>ORC integer type kind.</summary>
    private const int IntKind = 3;

    /// <summary>Map key column.</summary>
    private const int KeyColumn = 2;

    /// <summary>Map value struct column.</summary>
    private const int ValueColumn = 3;

    /// <summary>First struct field column.</summary>
    private const int LeftColumn = 4;

    /// <summary>Second struct field column.</summary>
    private const int RightColumn = 5;

    /// <summary>Unselected malformed field column.</summary>
    private const int SkippedColumn = 6;

    /// <summary>ORC collection length stream kind.</summary>
    private const int LengthStream = 2;

    /// <summary>Number of fixture rows and entries in the first map.</summary>
    private const int Count = 3;

    /// <summary>First map key.</summary>
    private const int FirstKey = 7;

    /// <summary>Second map key.</summary>
    private const int SecondKey = 9;

    /// <summary>Key whose value is null.</summary>
    private const int NullKey = 11;

    /// <summary>First selected left value.</summary>
    private const int FirstLeft = 2;

    /// <summary>Second selected left value.</summary>
    private const int SecondLeft = 4;

    /// <summary>First selected right value.</summary>
    private const int FirstRight = 3;

    /// <summary>Second selected right value.</summary>
    private const int SecondRight = 5;

    /// <summary>Map field name.</summary>
    private const string MapName = "attrs";

    /// <summary>First value field name.</summary>
    private const string LeftName = "left";

    /// <summary>Second value field name.</summary>
    private const string RightName = "right";

    /// <summary>Row reading keeps all keys while projecting map value structs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ProjectsMapValuesInRows()
    {
        await using var stream = Fixture();
        var rows = await OrcFile.ReadAsync(stream, Options(), CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Count);
        var values = new object?[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            values[index] = rows[index][MapName];
        }

        await VerifyAsync(values);
    }

    /// <summary>Batch reading preserves the same keys, nulls, and selected value fields.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ProjectsMapValuesInBatches()
    {
        await using var stream = Fixture();
        var batches = await OrcFile.ReadBatchesAsync(stream, Options(), CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].RowCount).IsEqualTo(Count);
        await Assert.That(string.Join(",", batches[0].FieldNames)).IsEqualTo(MapName);
        await VerifyAsync(batches[0].GetColumn(0).ToArray());
    }

    /// <summary>Creates the selected paths in reverse physical field order.</summary>
    /// <returns>The reader options.</returns>
    private static OrcReadOptions Options() => new() { FieldPaths = [[MapName, RightName], [MapName, LeftName]] };

    /// <summary>Checks keys, ordered fields, null map values, and empty maps.</summary>
    /// <param name="values">The map column values.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(object?[] values)
    {
        await Assert.That(values.Length).IsEqualTo(Count);
        var map = (IReadOnlyDictionary<object, object?>)values[0]!;
        await Assert.That(map.Count).IsEqualTo(Count);
        await CheckValueAsync(map[FirstKey], FirstLeft, FirstRight);
        await CheckValueAsync(map[SecondKey], SecondLeft, SecondRight);
        await Assert.That(map[NullKey]).IsNull();
        await Assert.That(values[1]).IsNull();
        await Assert.That(((IReadOnlyDictionary<object, object?>)values[KeyColumn]!).Count).IsEqualTo(0);
    }

    /// <summary>Checks a single projected struct value.</summary>
    /// <param name="value">The map value.</param>
    /// <param name="left">Expected left field.</param>
    /// <param name="right">Expected right field.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckValueAsync(object? value, int left, int right)
    {
        var fields = (IReadOnlyDictionary<string, object?>)value!;
        await Assert.That(fields.Count).IsEqualTo(KeyColumn);
        await Assert.That(string.Join(",", fields.Keys)).IsEqualTo("right,left");
        await Assert.That(fields[LeftName]).IsEqualTo((object)left);
        await Assert.That(fields[RightName]).IsEqualTo((object)right);
    }

    /// <summary>Creates a nullable map with two structs, a null value, and an unselected malformed stream.</summary>
    /// <returns>The ORC fixture stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream Fixture() => OrcFixture.Create(
        Count,
        [(StructKind, [1], [MapName]), (MapKind, [KeyColumn, ValueColumn], []), (IntKind, [], []),
            (StructKind, [LeftColumn, RightColumn, SkippedColumn], [LeftName, RightName, "bad"]), (IntKind, [], []), (IntKind, [], []), (IntKind, [], [])],
        [(1, 0, [0xff, 0xa0]), (1, LengthStream, [0xfe, 0x03, 0x00]),
            (KeyColumn, 1, [0xfd, 0x0e, 0x12, 0x16]), (ValueColumn, 0, [0xff, 0xc0]),
            (LeftColumn, 1, [0xfe, 0x04, 0x08]), (RightColumn, 1, [0xfe, 0x06, 0x0a]), (SkippedColumn, 1, [0xff])],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
