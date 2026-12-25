// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks validation of nested ORC export schemas.</summary>
public sealed class OrcNestedExportSchemaTests
{
    /// <summary>Outer field name.</summary>
    private const string ParentName = "parent";

    /// <summary>Invalid child counts are rejected before output begins.</summary>
    /// <param name="kind">Kind of the parent field.</param>
    /// <param name="count">Number of children.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcColumnKind.List, 0)]
    [Arguments(OrcColumnKind.List, 2)]
    [Arguments(OrcColumnKind.Map, 0)]
    [Arguments(OrcColumnKind.Map, 1)]
    [Arguments(OrcColumnKind.Map, 3)]
    [Arguments(OrcColumnKind.Struct, 0)]
    [Arguments(OrcColumnKind.Union, 0)]
    [Arguments(OrcColumnKind.Union, 257)]
    [Arguments(OrcColumnKind.Boolean, 1)]
    [Arguments(OrcColumnKind.Byte, 1)]
    [Arguments(OrcColumnKind.Short, 1)]
    [Arguments(OrcColumnKind.Int, 1)]
    [Arguments(OrcColumnKind.Long, 1)]
    [Arguments(OrcColumnKind.Float, 1)]
    [Arguments(OrcColumnKind.Double, 1)]
    [Arguments(OrcColumnKind.String, 1)]
    [Arguments(OrcColumnKind.Binary, 1)]
    [Arguments(OrcColumnKind.Timestamp, 1)]
    [Arguments(OrcColumnKind.TimestampInstant, 1)]
    [Arguments(OrcColumnKind.Decimal, 1)]
    [Arguments(OrcColumnKind.Date, 1)]
    public async Task InvalidChildCountIsRejected(OrcColumnKind kind, int count)
    {
        var children = new OrcColumn[count];
        for (var index = 0; index < count; index++)
        {
            children[index] = new(index.ToString(System.Globalization.CultureInfo.InvariantCulture), OrcColumnKind.Int);
        }

        var column = new OrcColumn(ParentName, kind) { Children = children };
        await AssertInvalidSchema(column);
    }

    /// <summary>A null child collection is rejected before output begins.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullChildrenAreRejected()
    {
        await using var output = new MemoryStream();
        OrcColumn[] columns = [new(ParentName, OrcColumnKind.List) { Children = null! }];
        await Assert.That(async () => await OrcFile.WriteAsync(output, columns, AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentNullException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Cycles in caller-owned child collections are rejected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CyclicSchemaIsRejected()
    {
        var children = new OrcColumn[1];
        var parent = new OrcColumn(ParentName, OrcColumnKind.List) { Children = children };
        children[0] = parent;
        await AssertInvalidSchema(parent);
    }

    /// <summary>Nested schemas cannot exceed the depth limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveDepthIsRejected()
    {
        const int excessiveDepth = 66;
        var column = new OrcColumn("leaf", OrcColumnKind.Int);
        for (var index = 0; index < excessiveDepth; index++)
        {
            column = new(ParentName, OrcColumnKind.List) { Children = [column] };
        }

        await AssertInvalidSchema(column);
    }

    /// <summary>The field limit counts descendants as well as top-level columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExcessiveTotalFieldCountIsRejected()
    {
        const int childCount = 1024;
        var children = new OrcColumn[childCount];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = new(index.ToString(System.Globalization.CultureInfo.InvariantCulture), OrcColumnKind.Int);
        }

        await AssertInvalidSchema(new(ParentName, OrcColumnKind.Struct) { Children = children });
    }

    /// <summary>Struct field names must be unique within their parent.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateStructFieldsAreRejected()
    {
        var column = new OrcColumn(ParentName, OrcColumnKind.Struct) { Children = [new("field", OrcColumnKind.Int), new("field", OrcColumnKind.String)] };
        await AssertInvalidSchema(column);
    }

    /// <summary>Checks schema rejection occurs without writing a header.</summary>
    /// <param name="column">Invalid root field.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertInvalidSchema(OrcColumn column)
    {
        await using var output = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(output, [column], AsyncEnumerable.Empty<object?[]>())).Throws<ArgumentException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }
}
