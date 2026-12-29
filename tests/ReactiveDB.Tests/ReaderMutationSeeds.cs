// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Creates small valid files with every kind of value, which the mutation tests change.</summary>
internal static class ReaderMutationSeeds
{
    /// <summary>Record with every physical type of Avro.</summary>
    internal const string AvroSchema = """
        {"type":"record","name":"Row","fields":[
          {"name":"i","type":"int"},{"name":"l","type":"long"},{"name":"f","type":"float"},{"name":"d","type":"double"},{"name":"b","type":"boolean"},
          {"name":"s","type":"string"},{"name":"y","type":"bytes"},{"name":"u","type":["null","int","string"]},{"name":"a","type":{"type":"array","items":"int"}},
          {"name":"m","type":{"type":"map","values":"string"}},{"name":"e","type":{"type":"enum","name":"E","symbols":["A","B"]}},
          {"name":"x","type":{"type":"fixed","name":"F","size":4}},{"name":"z","type":"null"},{"name":"next","type":["null","Row"]}]}
        """;

    /// <summary>Record with every logical type of Avro.</summary>
    internal const string LogicalSchema = """
        {"type":"record","name":"Row","fields":[
          {"name":"day","type":{"type":"int","logicalType":"date"}},{"name":"t","type":{"type":"long","logicalType":"time-micros"}},
          {"name":"ts","type":{"type":"long","logicalType":"timestamp-millis"}},{"name":"tm","type":{"type":"long","logicalType":"timestamp-micros"}},
          {"name":"tn","type":{"type":"long","logicalType":"timestamp-nanos"}},{"name":"n","type":{"type":"bytes","logicalType":"decimal","precision":20,"scale":2}},
          {"name":"g","type":{"type":"bytes","logicalType":"big-decimal"}},{"name":"r","type":{"type":"fixed","name":"D","size":12,"logicalType":"duration"}},
          {"name":"id","type":{"type":"string","logicalType":"uuid"}}]}
        """;

    /// <summary>Record without content, of which a block can declare many.</summary>
    internal const string EmptySchema = """{"type":"record","name":"Row","fields":[{"name":"z","type":"null"},{"name":"a","type":{"type":"array","items":"null"}}]}""";

    /// <summary>Record that the SQL readers declare.</summary>
    internal const string SmallSchema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"},{"name":"name","type":["null","string"]}]}""";

    /// <summary>Relationship types of a workbook.</summary>
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Rows in each ORC file, which has two stripes.</summary>
    private const int OrcRows = 12;

    /// <summary>Rows in one ORC stripe.</summary>
    private const int StripeRows = 8;

    /// <summary>ORC row without values.</summary>
    private const int NullRow = 5;

    /// <summary>Last name of a table and of its text column.</summary>
    private const string NameColumn = "name";

    /// <summary>Text column.</summary>
    private const string IdColumn = "id";

    /// <summary>Inner Avro record, whose end closes the recursion.</summary>
    private static readonly Dictionary<string, object?> Leaf = new()
    {
        ["i"] = 1, ["l"] = -2L, ["f"] = 1.5F, ["d"] = 2.5, ["b"] = true, ["s"] = "text é", ["y"] = "\u0001\u0002"u8.ToArray(), ["u"] = new AvroUnion(0, null),
        ["a"] = new object?[] { 1, 2, 3 }, ["m"] = new Dictionary<string, object?> { ["key"] = "value" }, ["e"] = "B", ["x"] = "abcd"u8.ToArray(), ["z"] = null, ["next"] = null,
    };

    /// <summary>Outer Avro record.</summary>
    private static readonly Dictionary<string, object?> Node = new(Leaf) { ["u"] = new AvroUnion(2, "branch"), ["next"] = Leaf };

    /// <summary>Physical values of the logical types.</summary>
    private static readonly Dictionary<string, object?> Logical = new()
    {
        ["day"] = 5, ["t"] = 6L, ["ts"] = 7L, ["tm"] = 8L, ["tn"] = 9L, ["n"] = "\u0001\u0002"u8.ToArray(), ["g"] = "\u0002\u0001\u0002\u0004"u8.ToArray(),
        ["r"] = "abcdefghijkl"u8.ToArray(), ["id"] = "6f9619ff-8b86-d011-b42d-00cf4fc964ff",
    };

    /// <summary>Fields of ORC files, one of each kind.</summary>
    private static readonly OrcColumn[] OrcColumns =
    [
        new("b", OrcColumnKind.Boolean), new("y", OrcColumnKind.Byte), new("h", OrcColumnKind.Short), new("i", OrcColumnKind.Int), new("l", OrcColumnKind.Long),
        new("f", OrcColumnKind.Float), new("d", OrcColumnKind.Double), new("s", OrcColumnKind.String), new("n", OrcColumnKind.Binary), new("t", OrcColumnKind.Timestamp),
        new("p", OrcColumnKind.Decimal) { Precision = 10, Scale = 2 }, new("a", OrcColumnKind.Date),
        new("items", OrcColumnKind.List) { Children = [new("item", OrcColumnKind.Int)] },
        new("lookup", OrcColumnKind.Map) { Children = [new("key", OrcColumnKind.String), new("value", OrcColumnKind.Long)] },
        new("record", OrcColumnKind.Struct) { Children = [new(NameColumn, OrcColumnKind.String)] },
        new("choice", OrcColumnKind.Union) { Children = [new("number", OrcColumnKind.Int), new("text", OrcColumnKind.String)] },
    ];

    /// <summary>Values of the ORC fields.</summary>
    private static readonly object?[] OrcValues =
    [
        true, (sbyte)-3, (short)300, 70_000, long.MinValue, 1.5F, -2.5, "text é", "\u0001\u0002"u8.ToArray(), new OrcTimestamp(-1, 100, false, "UTC"), new OrcDecimal(1234, 2),
        new DateOnly(2020, 2, 29), new object?[] { 1, null, -1 }, new Dictionary<object, object?> { ["key"] = 5L },
        new Dictionary<string, object?> { [NameColumn] = "inner" }, new OrcUnion(1, "branch"),
    ];

    /// <summary>Parts of a workbook with a table, defined names, styles and shared strings.</summary>
    private static readonly (string Path, string Xml)[] WorkbookParts =
    [
        ("xl/workbook.xml", $"""
            <workbook xmlns:r="{Office}"><workbookPr date1904="1"/><sheets><sheet name="Data" sheetId="1" r:id="rId1"/></sheets><definedNames>
            <definedName name="Area" localSheetId="0">Data!$B$2:$C$4</definedName><definedName name="Cell" hidden="1">'Data'!$B$2</definedName></definedNames></workbook>
            """),
        ("xl/_rels/workbook.xml.rels", $"""
            <Relationships><Relationship Id="rId1" Type="{Office}/worksheet" Target="worksheets/sheet1.xml"/>
            <Relationship Id="rId2" Type="{Office}/styles" Target="styles.xml"/><Relationship Id="rId3" Type="{Office}/sharedStrings" Target="sharedStrings.xml"/></Relationships>
            """),
        ("xl/worksheets/sheet1.xml", $"""
            <worksheet xmlns:r="{Office}"><sheetData><row r="2"><c r="B2" t="inlineStr"><is><t>Id</t></is></c><c r="C2" t="s"><v>0</v></c></row>
            <row r="3"><c r="B3" s="1"><v>44000.5</v></c><c r="C3" t="b"><v>1</v></c></row><row r="4"><c r="B4" t="d"><v>2024-01-02T03:04:05</v></c>
            <c r="C4" t="e"><v>#N/A</v></c><c r="D4" s="2"><f>A1</f><v>1.25</v></c></row></sheetData><tableParts count="1"><tablePart r:id="r1"/></tableParts></worksheet>
            """),
        ("xl/worksheets/_rels/sheet1.xml.rels", $"""<Relationships><Relationship Id="r1" Type="{Office}/table" Target="../tables/tab.xml"/></Relationships>"""),
        ("xl/tables/tab.xml", """
            <table displayName="Sensors" ref="B2:C4" headerRowCount="1" totalsRowCount="0"><tableColumns count="2"><tableColumn name="Id"/><tableColumn name="Value"/></tableColumns></table>
            """),
        ("xl/styles.xml", """
            <styleSheet><numFmts count="1"><numFmt numFmtId="164" formatCode="yyyy\-mm\-dd [h]:mm"/></numFmts>
            <cellXfs count="3"><xf numFmtId="0"/><xf numFmtId="14"/><xf numFmtId="164"/></cellXfs></styleSheet>
            """),
        ("xl/sharedStrings.xml", """<sst count="1"><si><r><t>Va</t></r><r><t xml:space="preserve">lue_x000D_</t></r></si></sst>"""),
    ];

    /// <summary>Rows of a worksheet with every type.</summary>
    private static readonly object?[][] SheetRows = [["Id", "Value"], [1, "a é"], [2.5, true], [null, new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Unspecified)]];

    /// <summary>Rows of a worksheet table.</summary>
    private static readonly object?[][] TableRows = [[3, "x"], [1, null]];

    /// <summary>Records of the small Avro file.</summary>
    private static readonly Dictionary<string, object?>[] SmallRecords = [new() { [IdColumn] = 1, [NameColumn] = "text é" }, new() { [IdColumn] = -2, [NameColumn] = null }];

    /// <summary>Two rows for the SQL readers.</summary>
    private static readonly object?[][] SmallRows = [[1, "text é"], [-2, null]];

    /// <summary>Writes Avro files with every codec.</summary>
    /// <returns>Files.</returns>
    internal static async Task<List<byte[]>> AvroAsync()
    {
        var files = new List<byte[]>();
        foreach (var codec in Enum.GetValues<AvroCodec>())
        {
            files.Add(await AvroFileAsync(AvroSchema, codec, Leaf, Node));
            files.Add(await AvroFileAsync(LogicalSchema, codec, Logical, Logical));
        }

        // Most changes of compressed blocks end in the decompression, so plain blocks come more often.
        files.Add(files[0]);
        files.Add(files[1]);
        files.Add(await AvroFileAsync(EmptySchema, AvroCodec.None, new Dictionary<string, object?> { ["z"] = null, ["a"] = new object?[] { null, null } }));
        return files;
    }

    /// <summary>Writes ORC files with every codec and one for each kind.</summary>
    /// <returns>Files.</returns>
    internal static async Task<List<byte[]>> OrcAsync()
    {
        var files = new List<byte[]>();
        foreach (var compression in Enum.GetValues<OrcCompression>())
        {
            files.Add(await OrcFileAsync(OrcColumns, OrcValues, compression));
        }

        for (var index = 0; index < OrcColumns.Length; index++)
        {
            files.Add(await OrcFileAsync([OrcColumns[index]], [OrcValues[index]], OrcCompression.None));
        }

        return files;
    }

    /// <summary>Writes workbooks: one of the library and one with the parts that only other applications write.</summary>
    /// <returns>Files.</returns>
    internal static async Task<List<byte[]>> WorkbooksAsync()
    {
        ExcelWorksheet[] sheets = [new("Data", SheetRows.ToAsyncEnumerable()), new("Other", TableRows.ToAsyncEnumerable()) { Table = new("Tab", ["K", "V"]) }];
        await using var written = new MemoryStream();
        await ExcelWorkbook.WriteSheetsTypedAsync(written, sheets, CancellationToken.None);
        return [written.ToArray(), ExcelTableFixture.Package(WorkbookParts).ToArray()];
    }

    /// <summary>Writes a small file for a SQL reader.</summary>
    /// <param name="format">Name of the format.</param>
    /// <returns>File with an integer and a text column.</returns>
    internal static async Task<byte[]> SmallAsync(string format)
    {
        if (format == "avro")
        {
            return await AvroFileAsync(SmallSchema, AvroCodec.None, SmallRecords);
        }

        await using var output = new MemoryStream();
        await (format == "orc"
            ? OrcFile.WriteAsync(output, [new(IdColumn, OrcColumnKind.Int), new(NameColumn, OrcColumnKind.String)], SmallRows.ToAsyncEnumerable(), CancellationToken.None)
            : ExcelWorkbook.WriteAsync(output, SmallRows.ToAsyncEnumerable(), CancellationToken.None));
        return output.ToArray();
    }

    /// <summary>Writes one Avro file.</summary>
    /// <param name="schema">Schema.</param>
    /// <param name="codec">Codec.</param>
    /// <param name="records">Records.</param>
    /// <returns>File.</returns>
    private static async Task<byte[]> AvroFileAsync(string schema, AvroCodec codec, params Dictionary<string, object?>[] records)
    {
        await using var output = new MemoryStream();
        await AvroFile.WriteAsync(output, schema, records.ToAsyncEnumerable<IReadOnlyDictionary<string, object?>>(), codec, CancellationToken.None);
        return output.ToArray();
    }

    /// <summary>Writes one ORC file with two stripes and a row of nulls.</summary>
    /// <param name="columns">Fields.</param>
    /// <param name="values">Values of the other rows.</param>
    /// <param name="compression">Codec.</param>
    /// <returns>File.</returns>
    private static async Task<byte[]> OrcFileAsync(OrcColumn[] columns, object?[] values, OrcCompression compression)
    {
        var rows = new object?[OrcRows][];
        Array.Fill(rows, values);
        rows[NullRow] = new object?[columns.Length];
        await using var output = new MemoryStream();
        await OrcFile.WriteAsync(output, columns, rows.ToAsyncEnumerable(), new OrcWriteOptions { Compression = compression, StripeRows = StripeRows }, CancellationToken.None);
        return output.ToArray();
    }
}
