// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.Tests;

/// <summary>Checks declared nested JSON COPY shapes and target-path diagnostics.</summary>
public sealed class CopyNestedShapeTests
{
    /// <summary>A list of structures with list fields.</summary>
    private const string ListType = "STRUCT(Items INTEGER[])[]";

    /// <summary>A structure containing a tuple and a nested list.</summary>
    private const string TupleType = "STRUCT(Outer TUPLE(INTEGER, INTEGER[]))";

    /// <summary>Preserves raw objects for text and document targets.</summary>
    /// <param name="declaration">Scalar target.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("JSON")]
    [Arguments("VARIANT")]
    [Arguments("VARCHAR(32)")]
    public async Task RetainsText(string declaration)
    {
        const string json = """{"value":1}""";
        using var document = JsonDocument.Parse(json);
        await Assert.That(SqlCopyJsonInput.Bind(declaration)(document.RootElement)).IsEqualTo(json);
    }

    /// <summary>Rejects a non-object record before projecting fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNonObjectRecord()
    {
        var input = new SqlCopyJsonInput(["id"], []);
        await Assert.That(() => input.Read("[]")).Throws<JsonException>();
    }

    /// <summary>Wrong JSON container shapes report the nested target field and one-based index.</summary>
    /// <param name="declaration">Target declaration.</param>
    /// <param name="json">Invalid JSON value.</param>
    /// <param name="path">Expected target path prefix.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(ListType, "{}", "$")]
    [Arguments(ListType, "[[]]", "$[1]")]
    [Arguments(ListType, "[{\"Items\":{}}]", "$[1].Items")]
    [Arguments(ListType, "[null,{\"Items\":[{}]}]", "$[2].Items[1]")]
    [Arguments(TupleType, "[]", "$")]
    [Arguments(TupleType, "{\"Outer\":{}}", "$.Outer")]
    [Arguments(TupleType, "{\"Outer\":[1,{}]}", "$.Outer[2]")]
    [Arguments(TupleType, "{\"Outer\":[1,[[]]]}", "$.Outer[2][1]")]
    public async Task WrongShapesRetainTargetPaths(string declaration, string json, string path)
    {
        var convert = SqlCopyJsonInput.Bind(declaration);
        using var document = JsonDocument.Parse(json);
        var error = await Assert.That(() => convert(document.RootElement)).Throws<FormatException>();
        await Assert.That(error!.Message).StartsWith($"Cannot convert nested value at {path}.");
    }

    /// <summary>Null containers and children are accepted at every declared nesting level.</summary>
    /// <param name="declaration">Target declaration.</param>
    /// <param name="json">Null-bearing JSON value.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(ListType, "null")]
    [Arguments(ListType, "[null]")]
    [Arguments(ListType, "[{\"Items\":null}]")]
    [Arguments(ListType, "[{\"Items\":[null]}]")]
    [Arguments(TupleType, "null")]
    [Arguments(TupleType, "{\"Outer\":null}")]
    [Arguments(TupleType, "{\"Outer\":[null,null]}")]
    [Arguments(TupleType, "{\"Outer\":[null,[null]]}")]
    public async Task NestedNullsPropagate(string declaration, string json)
    {
        var convert = SqlCopyJsonInput.Bind(declaration);
        using var document = JsonDocument.Parse(json);
        var result = convert(document.RootElement);
        if (document.RootElement.ValueKind == JsonValueKind.Null)
        {
            await Assert.That(result).IsNull();
        }
        else
        {
            await Assert.That(result).IsNotNull();
        }
    }
}
