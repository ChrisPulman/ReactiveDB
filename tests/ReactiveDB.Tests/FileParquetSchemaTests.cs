// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schema declarations and stream guards for Parquet file sources.</summary>
public sealed class FileParquetSchemaTests
{
    /// <summary>Parquet repeated field identifier.</summary>
    private const int Repeated = 2;

    /// <summary>Parquet LIST annotation.</summary>
    private const int ListType = 3;

    /// <summary>Parquet MAP annotation.</summary>
    private const int MapType = 2;

    /// <summary>Parquet BYTE_ARRAY physical type.</summary>
    private const int ByteArray = 6;

    /// <summary>Expected integer collection declaration.</summary>
    private const string IntegerList = "INTEGER[]";

    /// <summary>List column name.</summary>
    private const string ItemsName = "items";

    /// <summary>List element name.</summary>
    private const string ElementName = "element";

    /// <summary>Field name that cannot be expressed unquoted.</summary>
    private const string InvalidName = "bad-name";

    /// <summary>Map entry name.</summary>
    private const string EntriesName = "entries";

    /// <summary>Map value name.</summary>
    private const string ValueName = "value";

    /// <summary>Malformed Parquet input.</summary>
    private static readonly byte[] InvalidBytes = [1, 0, 1];

    /// <summary>Maps repeated values and both standard and legacy list encodings.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ListDeclarations()
    {
        const int fourthDepth = 4;
        ParquetSchemaRow[] repeated = [Node(ItemsName, 1, 1, Repeated)];
        ParquetSchemaRow[] legacy = [Node(ItemsName, 1, null, 1, 1, ListType), Node(ElementName, Repeated, 1, Repeated)];
        ParquetSchemaRow[] standard = [Node(ItemsName, 1, null, 1, 1, ListType), Node("list", Repeated, null, Repeated, 1), Node(ElementName, ListType, 1, 1)];
        ParquetSchemaRow[] unknown = [Node(ItemsName, 1, null, 1, 1, ListType), Node("list", Repeated, null, Repeated, 1),
            Node(ElementName, ListType, null, 1, 1), Node(InvalidName, fourthDepth, 1, 1)];
        await Assert.That(Parquet.FileDeclaration(repeated, 0)).IsEqualTo(IntegerList);
        await Assert.That(Parquet.FileDeclaration(legacy, 0)).IsEqualTo(IntegerList);
        await Assert.That(Parquet.FileDeclaration(standard, 0)).IsEqualTo(IntegerList);
        await Assert.That(Parquet.FileDeclaration(unknown, 0)).IsNull();
    }

    /// <summary>Maps nested structs and maps, and leaves unrepresentable fields unknown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NestedDeclarations()
    {
        const int three = 3;
        const int four = 4;
        ParquetSchemaRow[] map = [Node("m", 1, null, 1, 1, MapType), Node(EntriesName, Repeated, null, Repeated, Repeated),
            Node("key", three, 1, 0), Node(ValueName, three, ByteArray, 1, converted: 0)];
        ParquetSchemaRow[] keyOnly = [Node("m", 1, null, 1, 1, MapType), Node(EntriesName, Repeated, null, Repeated, 1), Node("key", three, 1, 0)];
        ParquetSchemaRow[] nested = [Node("s", 1, null, 1, Repeated), Node("inner", Repeated, null, 1, 1),
            Node("field", three, 1, 1), Node("other", Repeated, 1, 1)];
        ParquetSchemaRow[] oddName = [Node("s", 1, null, 1, 1), Node(InvalidName, Repeated, 1, 1)];
        ParquetSchemaRow[] oddFirst = [Node("s", 1, null, 1, 1), Node("1field", Repeated, 1, 1)];
        ParquetSchemaRow[] unknownValue = [Node("m", 1, null, 1, 1, MapType), Node(EntriesName, Repeated, null, Repeated, Repeated),
            Node("key", three, 1, 0), Node(ValueName, three, null, 1, 1), Node(InvalidName, four, 1, 1)];
        ParquetSchemaRow[] unknownKey = [Node("m", 1, null, 1, 1, MapType), Node(EntriesName, Repeated, null, Repeated, Repeated),
            Node("key", three, null, 0, 1), Node(InvalidName, four, 1, 1), Node(ValueName, three, 1, 1)];
        await Assert.That(Parquet.FileDeclaration(map, 0)).IsEqualTo("MAP(INTEGER, VARCHAR)");
        await Assert.That(Parquet.FileDeclaration(keyOnly, 0)).IsNull();
        await Assert.That(Parquet.FileDeclaration(nested, 0)).IsEqualTo("STRUCT(inner STRUCT(field INTEGER), other INTEGER)");
        await Assert.That(Parquet.FileDeclaration(oddName, 0)).IsNull();
        await Assert.That(Parquet.FileDeclaration(oddFirst, 0)).IsNull();
        await Assert.That(Parquet.FileDeclaration(unknownValue, 0)).IsNull();
        await Assert.That(Parquet.FileDeclaration(unknownKey, 0)).IsNull();
    }

    /// <summary>Rejects a non-readable stream and restores position after malformed metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task StreamGuardsAndPosition()
    {
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(async () => await SqlFileParquet.ReadAsync(closed, CancellationToken.None)).Throws<ArgumentException>();
        await using var unseekable = new System.IO.Compression.GZipStream(new MemoryStream(), System.IO.Compression.CompressionMode.Decompress);
        await Assert.That(async () => await SqlFileParquet.ReadAsync(unseekable, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(static async () => await SqlFileParquet.ReadAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await using var invalid = new MemoryStream(InvalidBytes, writable: false);
        invalid.Position = 1;
        await Assert.That(async () => await SqlFileParquet.ReadAsync(invalid, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(invalid.Position).IsEqualTo(1L);
        await Assert.That(invalid.CanRead).IsTrue();
    }

    /// <summary>Rejects SQL-ambiguous top-level names after reading the footer.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DuplicateNamesIgnoringCase()
    {
        ParquetField[] fields = [ParquetField.Scalar("id", typeof(int)), ParquetField.Scalar("ID", typeof(int))];
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), fields, stream, CancellationToken.None);
        stream.Position = 0;
        await Assert.That(async () => await SqlFileParquet.ReadAsync(stream, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(stream.Position).IsEqualTo(0L);
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Both UTC-adjusted and local TIME annotations decode to a time of day.</summary>
    /// <param name="utc">Whether the annotation is adjusted to UTC.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task TimeUsesTimeOnlyDeclaration(bool utc)
    {
        const int timeLogical = 7;
        var row = Node("clock", 1, 1, 1) with { LogicalType = timeLogical, QueryLogicalType = $"TimeType(isAdjustedToUTC={utc.ToString().ToLowerInvariant()})" };
        await Assert.That(Parquet.FileDeclaration([row], 0)).IsEqualTo("TIME");
    }

    /// <summary>Legacy timestamp annotations describe UTC instants, as the decoder confirms.</summary>
    /// <param name="converted">Legacy timestamp annotation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(9)]
    [Arguments(10)]
    public async Task LegacyTimestampUsesUtcDeclaration(int converted)
    {
        const int integer64 = 2;
        const int convertedField = 6;
        var row = Node("stamp", 1, integer64, 1, converted: converted);
        object?[] values = [0L];
        await Assert.That(Parquet.ReadConvertTimestamp(new() { [convertedField] = converted }, integer64, values)).IsTrue();
        await Assert.That(((DateTime)values[0]!).Kind).IsEqualTo(DateTimeKind.Utc);
        await Assert.That(Parquet.FileDeclaration([row], 0)).IsEqualTo("TIMESTAMP WITH TIME ZONE");
    }

    /// <summary>Modern timestamp annotations take precedence over legacy compatibility metadata.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ModernLocalTimestampRemainsLocal()
    {
        const int integer64 = 2;
        const int timestampLogical = 8;
        const int legacyMillis = 9;
        const string annotation = "TimestampType(isAdjustedToUTC=false, unit=TimeUnit(MILLIS=MilliSeconds()))";
        var row = Node("stamp", 1, integer64, 1, converted: legacyMillis) with { LogicalType = timestampLogical, QueryLogicalType = annotation };
        await Assert.That(Parquet.FileDeclaration([row], 0)).IsEqualTo("TIMESTAMP_MS");
    }

    /// <summary>Constructs a compact schema row for declaration mapping.</summary>
    /// <param name="name">Field name.</param>
    /// <param name="depth">Tree depth.</param>
    /// <param name="physical">Optional physical type.</param>
    /// <param name="repetition">Repetition mode.</param>
    /// <param name="children">Immediate child count.</param>
    /// <param name="converted">Optional converted annotation.</param>
    /// <returns>Schema row.</returns>
    private static ParquetSchemaRow Node(string name, int depth, long? physical, long repetition, long children = 0, long? converted = null) =>
        new(name, [], depth, physical, null, repetition, children, null, null, converted, null, null);
}
