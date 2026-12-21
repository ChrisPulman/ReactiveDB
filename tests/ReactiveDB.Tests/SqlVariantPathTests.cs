// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct variant path selection and extraction semantics.</summary>
public sealed class SqlVariantPathTests
{
    /// <summary>First array element.</summary>
    private const string First = "first";

    /// <summary>Last array element.</summary>
    private const string Last = "last";

    /// <summary>Existing null member.</summary>
    private const string Present = "present";

    /// <summary>Nonintegral extraction input.</summary>
    private const decimal Fraction = 1.5M;

    /// <summary>Single element array.</summary>
    private static readonly object?[] Single = [First];

    /// <summary>Array with a null child.</summary>
    private static readonly object?[] NullablePair = [First, null];

    /// <summary>Two element array.</summary>
    private static readonly object?[] Pair = [First, Last];

    /// <summary>Selects nested values through supported path syntaxes.</summary>
    /// <param name="path">Inspection path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$.items[0].value")]
    [Arguments("/items/0/value")]
    [Arguments("$[\"items\"][0][\"value\"]")]
    public async Task SelectsNestedValue(string path)
    {
        var root = new Dictionary<string, object?> { ["items"] = new object?[] { new Dictionary<string, object?> { ["value"] = "selected" } } };
        await Assert.That(SqlVariantPath.TryGet(root, path, out var found)).IsTrue();
        await Assert.That(found).IsEqualTo("selected");
    }

    /// <summary>Root selectors retain the original payload including null.</summary>
    /// <param name="path">Root selector.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("$")]
    public async Task SelectsRoot(string path)
    {
        var root = new object?[] { "item" };
        await Assert.That(SqlVariantPath.TryGet(root, path, out var found)).IsTrue();
        await Assert.That(ReferenceEquals(root, found)).IsTrue();
        await Assert.That(SqlVariantPath.TryGet(null, path, out found)).IsTrue();
        await Assert.That(found).IsNull();
    }

    /// <summary>Pointer escapes and literal direct keys preserve punctuation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreservesLiteralKeys()
    {
        var root = new Dictionary<string, object?> { ["a/b~c"] = "escaped", ["a.b"] = "literal", [string.Empty] = "empty", ["0"] = "numeric" };
        await Assert.That(SqlVariantPath.TryGet(root, "/a~1b~0c", out var escaped)).IsTrue();
        await Assert.That(escaped).IsEqualTo("escaped");
        await Assert.That(SqlVariantPath.TryGet(root, "a.b", out var literal)).IsTrue();
        await Assert.That(literal).IsEqualTo("literal");
        await Assert.That(SqlVariantPath.TryGet(root, "/", out var empty)).IsTrue();
        await Assert.That(empty).IsEqualTo("empty");
        await Assert.That(SqlVariantPath.TryGet(root, 0, out var numeric)).IsTrue();
        await Assert.That(numeric).IsEqualTo("numeric");
    }

    /// <summary>Existing null children differ from absent children.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinguishesMissingFromNull()
    {
        var root = new Dictionary<string, object?> { [Present] = null };
        await Assert.That(SqlVariantPath.TryGet(root, Present, out var found)).IsTrue();
        await Assert.That(found).IsNull();
        await Assert.That(SqlVariantPath.TryGet(root, "absent", out found)).IsFalse();
        await Assert.That(found).IsNull();
        var extracted = SqlVariantPath.Extract(root, Present);
        await Assert.That(extracted).IsNotNull();
        await Assert.That(extracted!.Value).IsNull();
        await Assert.That(SqlVariantPath.Extract(root, "absent")).IsNull();
    }

    /// <summary>Invalid traversal and array bounds yield missing paths.</summary>
    /// <param name="path">Missing selection.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("/2")]
    [Arguments("/-1")]
    [Arguments("/2147483648")]
    [Arguments("/name")]
    [Arguments("/0/child")]
    public async Task MissingArrayPaths(string path)
    {
        await Assert.That(SqlVariantPath.TryGet(NullablePair, path, out var found)).IsFalse();
        await Assert.That(found).IsNull();
    }

    /// <summary>Malformed inspection paths fail deterministically.</summary>
    /// <param name="path">Malformed path.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$.")]
    [Arguments("$name")]
    [Arguments("$[")]
    [Arguments("$[]")]
    [Arguments("$[-1]")]
    [Arguments("$[text]")]
    [Arguments("$[2147483648]")]
    [Arguments("$[\"unfinished")]
    [Arguments("$[\"key\"")]
    [Arguments("$[\"key\"x]")]
    [Arguments("$[\"bad\\q\"]")]
    [Arguments("$[\"trailing\\")]
    public async Task RejectsMalformedPaths(string path) =>
        await Assert.That(() => SqlVariantPath.TryGet(Single, path, out _)).Throws<FormatException>();

    /// <summary>Extraction uses one based positive and end relative negative positions.</summary>
    /// <param name="position">Extraction position.</param>
    /// <param name="expected">Expected child.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1, First)]
    [Arguments(2, Last)]
    [Arguments(-1, Last)]
    [Arguments(-2, First)]
    public async Task ExtractsArrayPosition(int position, string expected)
    {
        var extracted = SqlVariantPath.Extract(Pair, position);
        await Assert.That(extracted).IsNotNull();
        await Assert.That(extracted!.Value).IsEqualTo(expected);
    }

    /// <summary>Out of range extraction and wrong parent types are missing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtractionBoundsAndParentTypes()
    {
        var array = Single;
        await Assert.That(SqlVariantPath.Extract(array, long.MaxValue)).IsNull();
        await Assert.That(SqlVariantPath.Extract(array, long.MinValue)).IsNull();
        await Assert.That(SqlVariantPath.Extract(array, "1")).IsNull();
        await Assert.That(SqlVariantPath.Extract(null, 1)).IsNull();
        await Assert.That(SqlVariantPath.Extract("scalar", "key")).IsNull();
        await Assert.That(() => SqlVariantPath.Extract(array, 0)).Throws<FormatException>();
        await Assert.That(() => SqlVariantPath.Extract(array, Fraction)).Throws<FormatException>();
    }

    /// <summary>Quoted keys decode escapes and retain closing brackets within names.</summary>
    /// <param name="path">Quoted selection.</param>
    /// <param name="key">Decoded member name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("$[\"a]b\"]", "a]b")]
    [Arguments("$[\"a\\\"b\"]", "a\"b")]
    [Arguments("$[\"a\\\\b\"]", "a\\b")]
    [Arguments("$[\"\\u0061\"]", "a")]
    [Arguments("$[\"\"]", "")]
    public async Task DecodesQuotedKeys(string path, string key)
    {
        var root = new Dictionary<string, object?> { [key] = true };
        await Assert.That(SqlVariantPath.TryGet(root, path, out var found)).IsTrue();
        await Assert.That(found is true).IsTrue();
    }
}
