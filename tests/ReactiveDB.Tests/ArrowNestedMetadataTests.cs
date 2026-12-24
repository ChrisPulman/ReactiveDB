// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Rejects malformed independently encoded nested Arrow schema metadata.</summary>
public sealed class ArrowNestedMetadataTests
{
    /// <summary>Shared field name.</summary>
    private const string ValueName = "value";

    /// <summary>Arrow List union discriminator.</summary>
    private const byte ListTag = 12;

    /// <summary>Arrow Struct union discriminator.</summary>
    private const byte StructTag = 13;

    /// <summary>Arrow FixedSizeList union discriminator.</summary>
    private const byte FixedSizeListTag = 16;

    /// <summary>Arrow LargeList union discriminator.</summary>
    private const byte LargeListTag = 21;

    /// <summary>Field type descriptor slot.</summary>
    private const int TypeSlot = 3;

    /// <summary>Field dictionary descriptor slot.</summary>
    private const int DictionarySlot = 4;

    /// <summary>Field children vector slot.</summary>
    private const int ChildrenSlot = 5;

    /// <summary>Maximum supported container depth.</summary>
    private const int MaximumDepth = 32;

    /// <summary>Maximum supported total schema fields.</summary>
    private const int MaximumFields = 65_536;

    /// <summary>Integer fixture bit width.</summary>
    private const int IntegerBits = 32;

    /// <summary>Rejects a container beyond the supported recursion depth.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsExcessiveDepthAsync()
    {
        var field = IntField(ValueName, IntegerBits, false);
        for (var depth = 0; depth <= MaximumDepth; depth++)
        {
            field = Container(ListTag, field);
        }

        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Counts children against the total schema budget, including their parent.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsExcessiveTotalFieldsAsync()
    {
        var children = new SortedDictionary<int, object>[MaximumFields];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = IntField($"value{index}", IntegerBits, false);
        }

        await Assert.That(() => ReadAsync(Container(StructTag, children))).Throws<FormatException>();
    }

    /// <summary>List representations require exactly one child field.</summary>
    /// <param name="tag">List union discriminator.</param>
    /// <param name="childCount">Malformed number of children.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ListTag, 0)]
    [Arguments(ListTag, 2)]
    [Arguments(LargeListTag, 0)]
    [Arguments(LargeListTag, 2)]
    [Arguments(FixedSizeListTag, 0)]
    [Arguments(FixedSizeListTag, 2)]
    public async Task RejectsInvalidListChildCountAsync(byte tag, int childCount)
    {
        var children = new SortedDictionary<int, object>[childCount];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = IntField($"value{index}", IntegerBits, false);
        }

        await Assert.That(() => ReadAsync(Container(tag, children))).Throws<FormatException>();
    }

    /// <summary>Rejects nested union tags without their required descriptor tables.</summary>
    /// <param name="tag">Container union discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ListTag)]
    [Arguments(StructTag)]
    [Arguments(FixedSizeListTag)]
    [Arguments(LargeListTag)]
    public async Task RejectsMissingNestedDescriptorAsync(byte tag)
    {
        var field = Container(tag, IntField(ValueName, IntegerBits, false));
        _ = field.Remove(TypeSlot);
        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Rejects negative fixed-size list element counts.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsNegativeFixedSizeAsync()
    {
        var field = Container(FixedSizeListTag, IntField(ValueName, IntegerBits, false));
        field[TypeSlot] = new SortedDictionary<int, object> { [0] = -1 };
        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Rejects duplicate names within one struct.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDuplicateStructNamesAsync()
    {
        var field = Container(StructTag, IntField(ValueName, IntegerBits, false), IntField(ValueName, IntegerBits, false));
        await Assert.That(() => ReadAsync(field)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects dictionary encodings on every supported nested representation.</summary>
    /// <param name="tag">Container union discriminator.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(ListTag)]
    [Arguments(StructTag)]
    [Arguments(FixedSizeListTag)]
    [Arguments(LargeListTag)]
    public async Task RejectsDictionaryOnContainerAsync(byte tag)
    {
        var field = Container(tag, IntField(ValueName, IntegerBits, false));
        field[DictionarySlot] = Dictionary();
        await Assert.That(() => ReadAsync(field)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a dictionary leaf even through multiple nested containers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsDictionaryUnderContainerAsync()
    {
        var child = IntField(ValueName, IntegerBits, false);
        child[DictionarySlot] = Dictionary();
        var field = Container(StructTag, Container(ListTag, child));
        await Assert.That(() => ReadAsync(field)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a missing nested type descriptor.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsMissingDescriptor()
    {
        var field = Container(ListTag, IntField(ValueName, IntegerBits, false));
        _ = field.Remove(TypeSlot);
        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Checks structural equality independently of child array identity.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ComparesLayoutChildren()
    {
        var element = ArrowNestedType.Scalar(typeof(int));
        var first = ArrowNestedType.List(element).Field.Nested!;
        var second = ArrowNestedType.List(element).Field.Nested!;
        await Assert.That(first.Equals((object)second)).IsTrue();
        await Assert.That(first.GetHashCode()).IsEqualTo(second.GetHashCode());
        await Assert.That(first.Equals(new object())).IsFalse();
        await Assert.That(first.Equals(ArrowNestedType.LargeList(element).Field.Nested)).IsFalse();
        await Assert.That(first.Equals(ArrowNestedType.List(ArrowNestedType.Scalar(typeof(long))).Field.Nested)).IsFalse();
        await Assert.That(first.Equals(null)).IsFalse();
        var fixedList = ArrowNestedType.FixedSizeList(element, 0);
        await Assert.That(fixedList.Field.Nested!.Equals(ArrowNestedType.FixedSizeList(element, 1).Field.Nested)).IsFalse();
    }

    /// <summary>Creates a nested field fixture with explicit child metadata.</summary>
    /// <param name="tag">Container union discriminator.</param>
    /// <param name="children">Child field fixtures.</param>
    /// <returns>The nested field table.</returns>
    private static SortedDictionary<int, object> Container(byte tag, params SortedDictionary<int, object>[] children)
    {
        var field = Field("container", tag, false);
        field[ChildrenSlot] = children;
        return field;
    }

    /// <summary>Creates a valid dictionary descriptor rejected by nested schema rules.</summary>
    /// <returns>The dictionary encoding table.</returns>
    private static SortedDictionary<int, object> Dictionary() =>
        new() { [0] = 1L, [1] = new SortedDictionary<int, object> { [0] = IntegerBits, [1] = true } };

    /// <summary>Consumes a schema-only fixture through the public reader.</summary>
    /// <param name="field">Root field fixture.</param>
    /// <returns>Read completion.</returns>
    private static async Task ReadAsync(SortedDictionary<int, object> field)
    {
        await using var stream = new MemoryStream(SchemaFrame(field));
        _ = await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None);
    }
}
