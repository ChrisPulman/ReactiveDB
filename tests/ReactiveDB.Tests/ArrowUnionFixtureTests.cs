// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using static ReactiveDB.Tests.ArrowFlatBuilder;

namespace ReactiveDB.Tests;

/// <summary>Reads independent union layouts and rejects malformed metadata and selections.</summary>
public sealed class ArrowUnionFixtureTests
{
    /// <summary>Union type tag.</summary>
    private const byte UnionTag = 14;

    /// <summary>Field type table slot.</summary>
    private const int TypeSlot = 3;

    /// <summary>Field children vector slot.</summary>
    private const int ChildrenSlot = 5;

    /// <summary>Nonordinal fixture type code.</summary>
    private const int NonordinalCode = 7;

    /// <summary>Integer fixture payload.</summary>
    private const int Payload = 42;

    /// <summary>Integer fixture width.</summary>
    private const int IntegerWidth = 32;

    /// <summary>First invalid type code.</summary>
    private const int InvalidCode = 128;

    /// <summary>Invalid mode fixture.</summary>
    private const short InvalidMode = 2;

    /// <summary>Scenario containing repeated identifiers.</summary>
    private const int DuplicateIdsScenario = 4;

    /// <summary>Scenario with out-of-range identifier.</summary>
    private const int OutOfRangeScenario = 2;

    /// <summary>Scenario with absent identifier entries.</summary>
    private const int MissingIdsScenario = 3;

    /// <summary>Reads implicit or nonordinal type codes from independent layouts.</summary>
    /// <param name="dense">Whether offsets are present.</param>
    /// <param name="explicitIds">Whether to use explicit nonordinal codes.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task ReadsIndependentLayout(bool dense, bool explicitIds)
    {
        var field = UnionField(dense ? (short)1 : (short)0, explicitIds ? [NonordinalCode] : null);
        await using var input = new MemoryStream(CreateStream(field, dense, explicitIds ? (byte)NonordinalCode : (byte)0, 0, 1, 0));
        var rows = await ArrowIpc.ReadStreamAsync(input, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That((ArrowUnionValue)rows[0]["v"]!).IsEqualTo(new(explicitIds ? NonordinalCode : 0, Payload));
        input.Position = 0;
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        await using var output = new MemoryStream();
        await Assert.That(await ArrowIpc.WriteFileAsync(batch, output, CancellationToken.None)).IsEqualTo(1L);
        output.Position = 0;
        var exported = await ArrowIpc.ReadFileAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(exported["v"]).IsEqualTo(rows[0]["v"]);
    }

    /// <summary>Rejects invalid union metadata before payload access.</summary>
    /// <param name="scenario">Malformed metadata case.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    [Arguments(3)]
    [Arguments(4)]
    public async Task RejectsMetadata(int scenario)
    {
        var field = scenario switch
        {
            0 => UnionField(InvalidMode, null),
            1 => UnionField(0, [-1]),
            OutOfRangeScenario => UnionField(0, [InvalidCode]),
            MissingIdsScenario => UnionField(0, []),
            _ => UnionField(0, [0, 0]),
        };
        if (scenario == DuplicateIdsScenario)
        {
            field[ChildrenSlot] = new[] { IntField("a", IntegerWidth, true), IntField("b", IntegerWidth, true) };
        }

        await using var input = new MemoryStream(SchemaFrame(field));
        await Assert.That(async () => await ArrowIpc.ReadStreamAsync(input, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects missing tags, bad offsets, sparse lengths and parent nulls.</summary>
    /// <param name="dense">Whether to use dense offsets.</param>
    /// <param name="tag">Selected type code.</param>
    /// <param name="offset">Selected offset.</param>
    /// <param name="childLength">Physical child length.</param>
    /// <param name="nullCount">Parent null count.</param>
    /// <param name="trimTags">Whether tags are truncated.</param>
    /// <param name="trimOffsets">Whether offsets are truncated.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, (byte)1, 0, 1, 0, false, false)]
    [Arguments(true, (byte)0, -1, 1, 0, false, false)]
    [Arguments(true, (byte)0, 1, 1, 0, false, false)]
    [Arguments(true, (byte)0, 0, 1, 1, false, false)]
    [Arguments(false, (byte)0, 0, 0, 0, false, false)]
    [Arguments(true, (byte)0, 0, 1, 0, true, false)]
    [Arguments(true, (byte)0, 0, 1, 0, false, true)]
    public async Task RejectsSelections(bool dense, byte tag, int offset, int childLength, int nullCount, bool trimTags, bool trimOffsets)
    {
        var field = UnionField(dense ? (short)1 : (short)0, null);
        var bytes = CreateStream(field, dense, tag, offset, childLength, nullCount, (trimTags, trimOffsets));
        await using var input = new MemoryStream(bytes);
        await Assert.That(async () => await ArrowIpc.ReadStreamAsync(input, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Builds a schema containing one integer alternative.</summary>
    /// <param name="mode">Wire union mode.</param>
    /// <param name="ids">Optional explicit type identifiers.</param>
    /// <returns>Field table.</returns>
    private static SortedDictionary<int, object> UnionField(short mode, int[]? ids)
    {
        var type = new SortedDictionary<int, object> { [0] = mode };
        if (ids is not null)
        {
            type[1] = ids;
        }

        var field = Field("v", UnionTag, true);
        field[TypeSlot] = type;
        field[ChildrenSlot] = new[] { IntField("number", IntegerWidth, true) };
        return field;
    }

    /// <summary>Builds a union record independently from the managed writer.</summary>
    /// <param name="field">Schema.</param>
    /// <param name="dense">Whether offsets are present.</param>
    /// <param name="tag">Selected type code.</param>
    /// <param name="offset">Selected child offset.</param>
    /// <param name="childLength">Declared child length.</param>
    /// <param name="nullCount">Declared parent null count.</param>
    /// <param name="trim">Whether tags or offsets are absent.</param>
    /// <returns>IPC stream.</returns>
    private static byte[] CreateStream(SortedDictionary<int, object> field, bool dense, byte tag, int offset, int childLength, int nullCount, (bool Tags, bool Offsets) trim = default)
    {
        List<byte> body = [];
        List<long> buffers = [];
        AppendBuffer(body, buffers, trim.Tags ? [] : [tag]);
        if (dense)
        {
            var offsets = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(offsets, offset);
            AppendBuffer(body, buffers, trim.Offsets ? [] : offsets);
        }

        AppendBuffer(body, buffers, []);
        AppendBuffer(body, buffers, childLength == 0 ? [] : BitConverter.GetBytes(Payload));
        return [.. SchemaFrame(field), .. BatchFrame(Batch(1, [1, nullCount, childLength, 0], [.. buffers]), [.. body])];
    }

    /// <summary>Appends an aligned body buffer.</summary>
    /// <param name="body">Body bytes.</param>
    /// <param name="buffers">Buffer descriptors.</param>
    /// <param name="bytes">Payload.</param>
    private static void AppendBuffer(List<byte> body, List<long> buffers, byte[] bytes)
    {
        buffers.Add(body.Count);
        buffers.Add(bytes.Length);
        body.AddRange(bytes);
        while (body.Count % sizeof(long) != 0)
        {
            body.Add(0);
        }
    }
}
