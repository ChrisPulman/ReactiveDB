// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks invalid nested values are rejected by the ORC exporter.</summary>
public sealed class OrcNestedExportValueTests
{
    /// <summary>Name of the nested value.</summary>
    private const string FieldName = "value";

    /// <summary>Deliberately invalid scalar.</summary>
    private const string WrongValue = "not an integer";

    /// <summary>Rejects nested values that do not use the reader's CLR shapes.</summary>
    /// <param name="kind">Nested column kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcColumnKind.List)]
    [Arguments(OrcColumnKind.Map)]
    [Arguments(OrcColumnKind.Struct)]
    [Arguments(OrcColumnKind.Union)]
    public async Task WrongNestedShapeIsRejected(OrcColumnKind kind)
    {
        var column = Column(kind);
        object value = kind switch
        {
            OrcColumnKind.List => new List<object?>(),
            OrcColumnKind.Map => new Dictionary<string, object?>(),
            OrcColumnKind.Struct => Array.Empty<object?>(),
            _ => new object?[] { 0, 1 },
        };

        await Assert.That(async () => await WriteAsync(column, value)).Throws<InvalidDataException>();
    }

    /// <summary>Prevents interpreting valid containers as the wrong physical kind.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongContainerKind()
    {
        var list = Column(OrcColumnKind.List);
        await Assert.That(async () => await WriteAsync(list, new Dictionary<object, object?>())).Throws<InvalidDataException>();
        await Assert.That(async () => await WriteAsync(list, new OrcUnion(0, null))).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an invalid scalar even when it is inside a valid nested container.</summary>
    /// <param name="kind">Nested column kind.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(OrcColumnKind.List)]
    [Arguments(OrcColumnKind.Map)]
    [Arguments(OrcColumnKind.Struct)]
    [Arguments(OrcColumnKind.Union)]
    public async Task WrongNestedScalarIsRejected(OrcColumnKind kind)
    {
        var column = Column(kind);
        object value = kind switch
        {
            OrcColumnKind.List => new object?[] { WrongValue },
            OrcColumnKind.Map => new Dictionary<object, object?> { [1] = WrongValue },
            OrcColumnKind.Struct => new Dictionary<string, object?> { [FieldName] = WrongValue },
            _ => new OrcUnion(0, WrongValue),
        };

        await Assert.That(async () => await WriteAsync(column, value)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects union tags outside the declared child range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnionTagOutsideChildrenIsRejected() =>
        await Assert.That(static async () => await WriteAsync(Column(OrcColumnKind.Union), new OrcUnion(1, 1))).Throws<InvalidDataException>();

    /// <summary>Requires exactly the declared struct fields.</summary>
    /// <param name="extra">Whether to add an undeclared field instead of omitting the declared field.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MissingOrExtraStructFieldIsRejected(bool extra)
    {
        var value = new Dictionary<string, object?>();
        if (extra)
        {
            value[FieldName] = 1;
            value["extra"] = 1;
        }

        await Assert.That(async () => await WriteAsync(Column(OrcColumnKind.Struct), value)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects lists exceeding the per-value item limit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListOverOneMillionItemsIsRejected()
    {
        const int excessiveItemCount = 1_000_001;
        var value = new object?[excessiveItemCount];
        await Assert.That(async () => await WriteAsync(Column(OrcColumnKind.List), value)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects ambiguous names and incompatible equality.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidDictionaryKeys()
    {
        var wrong = new Dictionary<string, object?> { ["other"] = 1 };
        var insensitive = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["VALUE"] = 1 };
        var custom = new Dictionary<object, object?>(ReferenceEqualityComparer.Instance);
        await Assert.That(async () => await WriteAsync(Column(OrcColumnKind.Struct), wrong)).Throws<InvalidDataException>();
        await Assert.That(async () => await WriteAsync(Column(OrcColumnKind.Struct), insensitive)).Throws<InvalidDataException>();
        await Assert.That(async () => await WriteAsync(Column(OrcColumnKind.Map), custom)).Throws<InvalidDataException>();
    }

    /// <summary>Small encoded null streams still count against the expanded cell budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExpandedStripeLimit()
    {
        const int width = 16;
        const int limit = 1_000_000;
        var schema = new OrcColumn[width];
        var row = new object?[width];
        var repeated = new object?[limit];
        for (var i = 0; i < width; i++)
        {
            schema[i] = Column(OrcColumnKind.List) with { Name = i.ToString(System.Globalization.CultureInfo.InvariantCulture) };
            row[i] = repeated;
        }

        await using var output = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(output, schema, new[] { row }.ToAsyncEnumerable())).Throws<InvalidDataException>();
    }

    /// <summary>Creates a nested column with integer children.</summary>
    /// <param name="kind">Nested column kind.</param>
    /// <returns>A valid nested schema.</returns>
    private static OrcColumn Column(OrcColumnKind kind) => new("nested", kind)
    {
        Children = kind == OrcColumnKind.Map
            ? [new("key", OrcColumnKind.Int), new(FieldName, OrcColumnKind.Int)]
            : [new(FieldName, OrcColumnKind.Int)],
    };

    /// <summary>Writes one nested value to an isolated stream.</summary>
    /// <param name="column">Declared nested schema.</param>
    /// <param name="value">Nested value to write.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(OrcColumn column, object value)
    {
        await using var output = new MemoryStream();
        object?[][] rows = [[value]];
        await OrcFile.WriteAsync(output, [column], rows.ToAsyncEnumerable(), CancellationToken.None);
    }
}
