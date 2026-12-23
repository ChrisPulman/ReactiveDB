// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC struct field selection and ordering.</summary>
public sealed class OrcFieldStructTests
{
    /// <summary>Selected root structure name.</summary>
    private const string DeviceName = "device";

    /// <summary>Selected root scalar name.</summary>
    private const string SequenceName = "sequence";

    /// <summary>ORC struct kind.</summary>
    private const int StructKind = 12;

    /// <summary>ORC integer kind.</summary>
    private const int IntegerKind = 3;

    /// <summary>Column identifier for the nested struct.</summary>
    private const int MetadataColumn = 2;

    /// <summary>Column identifier for the first nested field.</summary>
    private const int FirstColumn = 3;

    /// <summary>Column identifier for the second nested field.</summary>
    private const int SecondColumn = 4;

    /// <summary>Column identifier for the first direct integer.</summary>
    private const int HorizontalColumn = 5;

    /// <summary>Column identifier for the second direct integer.</summary>
    private const int VerticalColumn = 6;

    /// <summary>Column identifier for the other root field.</summary>
    private const int SequenceColumn = 7;

    /// <summary>Column identifier for an intentionally malformed unselected field.</summary>
    private const int BrokenColumn = 8;

    /// <summary>First nested field value.</summary>
    private const int FirstValue = 11;

    /// <summary>Second nested field value.</summary>
    private const int SecondValue = 22;

    /// <summary>First direct integer value.</summary>
    private const int HorizontalValue = 33;

    /// <summary>Second direct integer value.</summary>
    private const int VerticalValue = 44;

    /// <summary>Other root field value.</summary>
    private const int SequenceValue = 55;

    /// <summary>Shared prefixes keep first-request order at the root and within nested structs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SharedPrefixesPreserveRequestOrder()
    {
        await using var source = CreateFixture();
        var options = new OrcReadOptions { FieldPaths = [[SequenceName], [DeviceName, "y"], [DeviceName, "meta", "b"], [DeviceName, "meta", "a"], [DeviceName, "x"]] };
        var rows = await OrcFile.ReadAsync(source, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        var row = rows[0];
        await Assert.That(row.Keys.SequenceEqual([SequenceName, DeviceName])).IsTrue();
        await Assert.That(row[SequenceName]).IsEqualTo(SequenceValue);
        var device = (IReadOnlyDictionary<string, object?>)row[DeviceName]!;
        await Assert.That(device.Keys.SequenceEqual(["y", "meta", "x"])).IsTrue();
        await Assert.That(device["y"]).IsEqualTo(VerticalValue);
        await Assert.That(device["x"]).IsEqualTo(HorizontalValue);
        var metadata = (IReadOnlyDictionary<string, object?>)device["meta"]!;
        await Assert.That(metadata.Keys.SequenceEqual(["b", "a"])).IsTrue();
        await Assert.That(metadata["a"]).IsEqualTo(FirstValue);
        await Assert.That(metadata["b"]).IsEqualTo(SecondValue);
    }

    /// <summary>Selecting a whole struct returns all descendants in their physical order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WholeParentPreservesAllFieldsInBatch()
    {
        await using var source = CreateFixture();
        var options = new OrcReadOptions { FieldPaths = [[DeviceName]] };
        var batches = await OrcFile.ReadBatchesAsync(source, options, CancellationToken.None).ToArrayAsync();
        await Assert.That(batches.Length).IsEqualTo(1);
        await Assert.That(batches[0].FieldNames.SequenceEqual([DeviceName])).IsTrue();
        await Assert.That(batches[0].RowCount).IsEqualTo(1);
        var device = (IReadOnlyDictionary<string, object?>)batches[0].GetColumn(0).ToArray()[0]!;
        await Assert.That(device.Keys.SequenceEqual(["meta", "x", "y"])).IsTrue();
        await Assert.That(device["x"]).IsEqualTo(HorizontalValue);
        await Assert.That(device["y"]).IsEqualTo(VerticalValue);
        var metadata = (IReadOnlyDictionary<string, object?>)device["meta"]!;
        await Assert.That(metadata.Keys.SequenceEqual(["a", "b"])).IsTrue();
        await Assert.That(metadata["a"]).IsEqualTo(FirstValue);
        await Assert.That(metadata["b"]).IsEqualTo(SecondValue);
    }

    /// <summary>Builds one nested struct and a malformed unselected sibling stream.</summary>
    /// <returns>A readable fixture stream.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static MemoryStream CreateFixture() => OrcFixture.Create(
        1,
        [
            (StructKind, [1, SequenceColumn, BrokenColumn], [DeviceName, SequenceName, "bad"]),
            (StructKind, [MetadataColumn, HorizontalColumn, VerticalColumn], ["meta", "x", "y"]),
            (StructKind, [FirstColumn, SecondColumn], ["a", "b"]),
            (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], []),
            (IntegerKind, [], []), (IntegerKind, [], []), (IntegerKind, [], []),
        ],
        [
            (FirstColumn, 1, [0xff, 0x16]), (SecondColumn, 1, [0xff, 0x2c]),
            (HorizontalColumn, 1, [0xff, 0x42]), (VerticalColumn, 1, [0xff, 0x58]),
            (SequenceColumn, 1, [0xff, 0x6e]), (BrokenColumn, 1, [0xff]),
        ],
        [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
}
