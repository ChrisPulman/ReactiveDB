// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB.Tests;

/// <summary>Checks union schema identity and recursive payload ownership.</summary>
public sealed class ArrowUnionCoverageTests
{
    /// <summary>Shared alternative and struct child name.</summary>
    private const string ValueName = "value";

    /// <summary>Structural schema hashing includes nonempty union type-code vectors.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task HashesUnionTypeCodes()
    {
        var fields = new Dictionary<string, ArrowNestedType> { [ValueName] = ArrowNestedType.Scalar(typeof(int)) };
        var first = ArrowNestedType.SparseUnion(fields).Field.Nested!;
        var second = ArrowNestedType.SparseUnion(fields).Field.Nested!;
        var different = new ArrowChildLayout(ArrowIpc.UnionType, 0, first.Children) { UnionTypeIds = [1] };
        await Assert.That(first.Equals(second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals(different)).IsFalse();
    }

    /// <summary>Type codes distinguish dictionary values even when their payloads are equal.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesUnionTypeCodes()
    {
        var comparer = ArrowDictionaryComparer.Instance;
        var first = new ArrowUnionValue(0, null);
        var same = new ArrowUnionValue(0, null);
        var different = new ArrowUnionValue(1, null);
        await Assert.That(comparer.Equals(first, same)).IsTrue();
        await Assert.That(comparer.GetHashCode(first)).IsEqualTo(comparer.GetHashCode(same));
        await Assert.That(comparer.Equals(first, different)).IsFalse();
        await Assert.That(comparer.Equals(different, first)).IsFalse();
        await Assert.That(comparer.Equals(first, new ArrowUnionValue(0, 1))).IsFalse();
    }

    /// <summary>Read-only wrappers copy with ordinal field identity and independent binary payloads.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task CopiesReadOnlyStructPayload()
    {
        byte[] bytes = [1];
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { [ValueName] = bytes };
        var source = new ReadOnlyDictionary<string, object?>(fields);
        var copy = (Dictionary<string, object?>)ArrowIpc.CopyNested(source)!;
        await Assert.That(copy.Comparer).IsEqualTo(StringComparer.Ordinal);
        await Assert.That(copy.ContainsKey(ValueName.ToUpperInvariant())).IsFalse();
        ((byte[])copy[ValueName]!)[0] = 0;
        await Assert.That(bytes[0]).IsEqualTo((byte)1);
    }
}
