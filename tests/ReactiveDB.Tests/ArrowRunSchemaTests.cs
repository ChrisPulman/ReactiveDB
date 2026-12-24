// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Validates independently encoded Arrow run-end encoded schema metadata.</summary>
public sealed class ArrowRunSchemaTests
{
    /// <summary>Arrow Boolean union discriminator.</summary>
    private const byte BooleanTag = 6;

    /// <summary>Arrow RunEndEncoded union discriminator.</summary>
    private const byte RunEndEncodedTag = 22;

    /// <summary>Field type descriptor slot.</summary>
    private const int TypeSlot = 3;

    /// <summary>Field children vector slot.</summary>
    private const int ChildrenSlot = 5;

    /// <summary>Integer descriptor signedness slot.</summary>
    private const int SignedSlot = 1;

    /// <summary>Fixture value bit width.</summary>
    private const int ValueBits = 32;

    /// <summary>Accepts each supported signed run-end width.</summary>
    /// <param name="bits">Run-end integer bit width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task AcceptsSignedRunEndsAsync(int bits) =>
        await Assert.That(await ReadAsync(Run(Ends(bits), Value()))).IsEqualTo(0);

    /// <summary>Requires exactly two children for a run-end encoded field.</summary>
    /// <param name="count">Number of child fields.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(3)]
    public async Task RejectsInvalidChildCountAsync(int count)
    {
        var children = new SortedDictionary<int, object>[count];
        for (var index = 0; index < children.Length; index++)
        {
            children[index] = IntField($"child{index}", ValueBits, false);
        }

        await Assert.That(() => ReadAsync(Run(children))).Throws<FormatException>();
    }

    /// <summary>Requires the run ends to be non-nullable.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsNullableRunEndsAsync() =>
        await Assert.That(static () => ReadAsync(Run(Ends(ValueBits, true), Value()))).Throws<FormatException>();

    /// <summary>Rejects unsigned integer run ends at every otherwise supported width.</summary>
    /// <param name="bits">Run-end integer bit width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(16)]
    [Arguments(32)]
    [Arguments(64)]
    public async Task RejectsUnsignedRunEndsAsync(int bits)
    {
        var ends = Ends(bits);
        ((SortedDictionary<int, object>)ends[TypeSlot])[SignedSlot] = false;
        await Assert.That(() => ReadAsync(Run(ends, Value()))).Throws<FormatException>();
    }

    /// <summary>Rejects signed integers outside the supported run-end widths.</summary>
    /// <param name="bits">Run-end integer bit width.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(128)]
    public async Task RejectsUnsupportedRunEndWidthAsync(int bits) =>
        await Assert.That(() => ReadAsync(Run(Ends(bits), Value()))).Throws<FormatException>();

    /// <summary>Requires the first child to be an integer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsNonIntegerRunEndsAsync() =>
        await Assert.That(static () => ReadAsync(Run(Field("run_ends", BooleanTag, false), Value()))).Throws<FormatException>();

    /// <summary>Requires a type descriptor for the run-end encoded field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task RejectsMissingRunDescriptorAsync()
    {
        var field = Run(Ends(ValueBits), Value());
        _ = field.Remove(TypeSlot);
        await Assert.That(() => ReadAsync(field)).Throws<FormatException>();
    }

    /// <summary>Creates a run-end encoded field with explicit children.</summary>
    /// <param name="children">Run-end and value fields.</param>
    /// <returns>The field table.</returns>
    private static SortedDictionary<int, object> Run(params SortedDictionary<int, object>[] children)
    {
        var field = Field("run", RunEndEncodedTag, true);
        field[ChildrenSlot] = children;
        return field;
    }

    /// <summary>Creates a signed integer run-end field.</summary>
    /// <param name="bits">Integer bit width.</param>
    /// <param name="nullable">Whether nulls are allowed.</param>
    /// <returns>The run-end field table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SortedDictionary<int, object> Ends(int bits, bool nullable = false) => IntField("run_ends", bits, nullable);

    /// <summary>Creates a nullable integer value field.</summary>
    /// <returns>The value field table.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SortedDictionary<int, object> Value() => IntField("values", ValueBits, true);

    /// <summary>Consumes a schema-only fixture through the public reader.</summary>
    /// <param name="field">Root field fixture.</param>
    /// <returns>The number of rows read.</returns>
    private static async Task<int> ReadAsync(SortedDictionary<int, object> field)
    {
        await using var stream = new MemoryStream(SchemaFrame(field));
        return (await ArrowIpcTests.ReadAllAsync(stream, CancellationToken.None)).Count;
    }
}
