// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Validates malformed values inside otherwise correctly framed sort entries.</summary>
public sealed class SqlSortEntryCodecCorruptionTests
{
    /// <summary>A null value tag.</summary>
    private const byte Null = 0;

    /// <summary>A byte value tag.</summary>
    private const byte ByteValue = 2;

    /// <summary>UTF-16 text tag.</summary>
    private const byte Text = 13;

    /// <summary>A date tag.</summary>
    private const byte Date = 16;

    /// <summary>A GUID tag.</summary>
    private const byte GuidValue = 19;

    /// <summary>An array tag.</summary>
    private const byte ArrayValue = 22;

    /// <summary>A stored row tag.</summary>
    private const byte Record = 23;

    /// <summary>A projected row tag.</summary>
    private const byte RowDictionary = 24;

    /// <summary>A bit string tag.</summary>
    private const byte Bits = 29;

    /// <summary>A composite identity tag.</summary>
    private const byte Composite = 31;

    /// <summary>List tag.</summary>
    private const byte ListValue = 34;

    /// <summary>Names that compare equal under the row identifier rules.</summary>
    private static readonly char[] DuplicateNames = ['a', 'A'];

    /// <summary>Key tuples and composite identities require an array value.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidIdentityTuplesAreRejected()
    {
        var invalidKeys = SqlSortEntryCodec.Encode(new(0, [], null));
        invalidKeys[sizeof(long)] = Null;
        await Assert.That(() => SqlSortEntryCodec.Decode(invalidKeys)).Throws<InvalidDataException>();
        await RejectPayload(static writer =>
        {
            writer.Write(Composite);
            writer.Write(Null);
        });
        await RejectPayload(static writer =>
        {
            writer.Write(ListValue);
            writer.Write(Null);
        });
    }

    /// <summary>Records require both an identity and an array of field values.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidRecordsAreRejected()
    {
        await RejectPayload(static writer =>
        {
            writer.Write(Record);
            writer.Write(Null);
        });
        await RejectPayload(static writer =>
        {
            writer.Write(Record);
            writer.Write(ByteValue);
            writer.Write((byte)1);
            writer.Write(Null);
        });
    }

    /// <summary>Derived rows reject non-string names and case-insensitive duplicates.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task InvalidDictionaryFieldsAreRejected()
    {
        await RejectPayload(static writer =>
        {
            writer.Write(RowDictionary);
            writer.Write(1);
            writer.Write(Null);
            writer.Write(Null);
        });
        await RejectPayload(static writer =>
        {
            writer.Write(RowDictionary);
            writer.Write(DuplicateNames.Length);
            foreach (var name in DuplicateNames)
            {
                writer.Write(Text);
                writer.Write(1);
                writer.Write((ushort)name);
                writer.Write(Null);
            }
        });
    }

    /// <summary>Bit widths must be nonnegative and match the physical bytes.</summary>
    /// <param name="length">Invalid logical bit width.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(9)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task InvalidBitWidthsAreRejected(int length) =>
        RejectPayload(writer =>
        {
            writer.Write(Bits);
            writer.Write(length);
            writer.Write(1);
            writer.Write(Null);
        });

    /// <summary>A fixed-width GUID cannot consume missing bytes.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task TruncatedGuidIsRejected() =>
        RejectPayload(static writer =>
        {
            writer.Write(GuidValue);
            const int incompleteGuidBytes = 15;
            writer.Write(new byte[incompleteGuidBytes]);
        });

    /// <summary>Invalid domain values are reported as corrupt spill data.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task InvalidTemporalDomainIsRejected() =>
        RejectPayload(static writer =>
        {
            writer.Write(Date);
            writer.Write(-1);
        });

    /// <summary>Corrupt recursive payloads cannot exceed the bounded decoding depth.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task ExcessiveNestingIsRejected() =>
        RejectPayload(static writer =>
        {
            const int excessiveDepth = 66;
            for (var depth = 0; depth < excessiveDepth; depth++)
            {
                writer.Write(ArrayValue);
                writer.Write(1);
            }

            writer.Write(Null);
        });

    /// <summary>Enum values resolve in the catalog of the statement, and unknown types or labels are rejected.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EnumValuesResolveInTheirCatalog()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TYPE mood AS ENUM ('sad', 'ok')", CancellationToken.None);
        var definitions = db.Current.Definitions;
        var type = definitions.Types["mood"];
        var value = type.Convert("ok");
        var bytes = SqlSortEntryCodec.Encode(new(0, [value], null));
        using (SqlNamedType.Enter(definitions))
        {
            await Assert.That(SqlSortEntryCodec.Decode(bytes).Keys[0]).IsSameReferenceAs(value);
            var unknown = SqlSortEntryCodec.Encode(new(0, [value], null));
            unknown[^(sizeof(char) + 1)] = (byte)'x';
            await Assert.That(() => SqlSortEntryCodec.Decode(unknown)).Throws<InvalidDataException>();
        }

        await Assert.That(() => SqlSortEntryCodec.Decode(bytes)).Throws<InvalidDataException>();
    }

    /// <summary>Typed nulls and values of a domain outside the catalog cannot be spilled.</summary>
    /// <param name="label">Label, or null.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("ok")]
    public async Task EnumValuesWithoutCatalogAreRejected(string? label)
    {
        var value = new SqlEnumDomain("db", "main", "mood", ["sad", "ok"]).CreateValue(label);
        await Assert.That(() => SqlSortEntryCodec.Encode(new(0, [value], null))).Throws<InvalidOperationException>();
    }

    /// <summary>Empty compound values preserve valid zero lengths.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task EmptyCompoundValuesRoundTrip()
    {
        var entry = new SqlSortEntry(0, [], new object?[]
        {
            string.Empty, Array.Empty<byte>(), new Blob([]), BitString.Parse(string.Empty),
            new Dictionary<string, object?>(),
        });
        var bytes = SqlSortEntryCodec.Encode(entry);
        var decoded = SqlSortEntryCodec.Decode(bytes);
        await Assert.That(SqlSortEntryCodec.Encode(decoded).AsSpan().SequenceEqual(bytes)).IsTrue();
    }

    /// <summary>Builds an otherwise valid entry around a corrupt payload.</summary>
    /// <param name="writePayload">Writes the malformed payload.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task RejectPayload(Action<BinaryWriter> writePayload)
    {
        await using var stream = new MemoryStream();
        await using var writer = new BinaryWriter(stream);
        writer.Write(0L);
        writer.Write(ArrayValue);
        writer.Write(0);
        writePayload(writer);
        var bytes = stream.ToArray();
        await Assert.That(() => SqlSortEntryCodec.Decode(bytes)).Throws<InvalidDataException>();
    }
}
