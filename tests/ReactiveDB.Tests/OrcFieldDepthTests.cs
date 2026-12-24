// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks implicit list traversal and bounded physical projection depth.</summary>
public sealed class OrcFieldDepthTests
{
    /// <summary>ORC structure type identifier.</summary>
    private const int StructKind = 12;

    /// <summary>ORC list type identifier.</summary>
    private const int ListKind = 10;

    /// <summary>ORC integer type identifier.</summary>
    private const int IntegerKind = 3;

    /// <summary>Nested list column.</summary>
    private const int InnerList = 2;

    /// <summary>Nested structure column.</summary>
    private const int InnerStruct = 3;

    /// <summary>Selected integer column.</summary>
    private const int SelectedColumn = 4;

    /// <summary>Excluded malformed column.</summary>
    private const int ExcludedColumn = 5;

    /// <summary>Selected leaf value.</summary>
    private const int ExpectedValue = 7;

    /// <summary>Physical nesting exceeding the supported limit.</summary>
    private const int ExcessDepth = 66;

    /// <summary>Two implicit list levels do not consume extra field-path segments.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task FieldPathTraversesRepeatedLists()
    {
        await using var stream = OrcFixture.Create(
            1,
            [(StructKind, [1], ["v"]), (ListKind, [InnerList], []), (ListKind, [InnerStruct], []),
                (StructKind, [SelectedColumn, ExcludedColumn], ["x", "broken"]), (IntegerKind, [], []), (IntegerKind, [], [])],
            [(1, InnerList, [0xff, 1]), (InnerList, InnerList, [0xff, 1]),
                (SelectedColumn, 1, [0xff, 0x0e]), (ExcludedColumn, 1, [0xff])],
            [(0, 0), (0, 0), (0, 0), (0, 0), (0, 0), (0, 0)]);
        var options = new OrcReadOptions { FieldPaths = [["v", "x"]] };
        var row = await OrcFile.ReadAsync(stream, options, CancellationToken.None).SingleAsync();
        var outer = (object?[])row["v"]!;
        var inner = (object?[])outer[0]!;
        var fields = (IReadOnlyDictionary<string, object?>)inner[0]!;
        await Assert.That(fields.Count).IsEqualTo(1);
        await Assert.That(fields["x"]).IsEqualTo(ExpectedValue);
    }

    /// <summary>Excess physical list nesting fails even when the row window requests no data.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ExcessPhysicalDepthIsRejectedBeforeDataDecode()
    {
        const int endpoints = 2;
        var types = new (int Kind, int[] Children, string[] Names)[ExcessDepth + endpoints];
        types[0] = (StructKind, [1], ["v"]);
        for (var index = 1; index <= ExcessDepth; index++)
        {
            types[index] = (ListKind, [index + 1], []);
        }

        types[^1] = (IntegerKind, [], []);
        var encodings = new (int Encoding, int DictionarySize)[types.Length];
        await using var stream = OrcFixture.Create(1, types, [], encodings);
        var options = new OrcReadOptions { FieldPaths = [["v"]], Limit = 0 };
        await Assert.That(async () => await OrcFile.ReadAsync(stream, options, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
