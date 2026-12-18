// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks independent file annotation wire metadata.</summary>
public sealed class ParquetReferenceAnnotationTests
{
    /// <summary>File annotation tag.</summary>
    private const int FileTag = 19;

    /// <summary>Reads a file reference with optional inline bytes.</summary>
    /// <param name="wire">Independent footer bytes.</param>
    /// <param name="tag">Expected logical tag.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("1502193C480172150200350218016715025C0C26000000150C25021806696E6C696E65001600190C00", 19)]
    [Arguments("1502194C480172150200350218016715025C0C281506000000350418046C697374150200150825001807656C656D656E74001600190C00", 20)]
    public async Task ReadsFileReferenceLabel(string wire, int tag)
    {
        var footer = Convert.FromHexString(wire);
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        var rows = await Parquet.ReadSchemaAsync(stream, default);
        await Assert.That(rows[1].LogicalType).IsEqualTo(tag);
        await foreach (var row in Parquet.QuerySchemaAsync(stream, "SELECT logical_type FROM parquet_schema('input') WHERE name = 'g'", default))
        {
            var expected = tag == FileTag ? "FileType()" : "FiniteVectorType(num_elements=3)";
            await Assert.That(row["logical_type"]).IsEqualTo(expected);
        }
    }

    /// <summary>Rejects malformed vector annotations using independent wire mutations.</summary>
    /// <param name="find">Wire fragment.</param>
    /// <param name="replace">Malformed replacement.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("150600", "150000")]
    [Arguments("150600", "150100")]
    [Arguments("0C28150600", "0C2800")]
    [Arguments("1801671502", "1801671504")]
    [Arguments("3502180167", "3504180167")]
    [Arguments("350418046C697374", "350218046C697374")]
    [Arguments("18046C697374", "18046C697375")]
    [Arguments("1807656C656D656E74", "1807656C656D656E75")]
    [Arguments("15082500", "15082502")]
    [Arguments("15082500", "150C2500")]
    [Arguments("480172150200", "48017215025C0C26000000")]
    [Arguments("3502180167", "15002502180167")]
    [Arguments("350418046C697374150200", "1500250418046C697374150200")]
    [Arguments("350418046C697374150200", "350418046C697374150400")]
    [Arguments("1807656C656D656E7400", "1807656C656D656E74150200")]
    [Arguments("150600", "1506150200")]
    [Arguments("15082500", "150E15041500")]
    [Arguments("150825001807656C656D656E7400", "150225001807656C656D656E746C6C000000")]
    [Arguments("150825001807656C656D656E7400", "150825001807656C656D656E746C6C000000")]
    [Arguments("15082500", "15062500")]
    [Arguments("15082500", "15102500")]
    [Arguments("15082500", "15012500")]
    public async Task RejectsMalformedVector(string find, string replace)
    {
        const string wire = "1502194C480172150200350218016715025C0C281506000000350418046C697374150200150825001807656C656D656E74001600190C00";
        var footer = Convert.FromHexString(wire.Replace(find, replace, StringComparison.Ordinal));
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        await Assert.That(async () => await Parquet.ReadSchemaAsync(stream, default)).Throws<FormatException>();
    }

    /// <summary>Rejects malformed file annotations using independent wire mutations.</summary>
    /// <param name="find">Wire fragment.</param>
    /// <param name="replace">Malformed replacement.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("0C2600", "0C26150200")]
    [Arguments("3502180167", "3504180167")]
    [Arguments("150C2502", "15022502")]
    [Arguments("150C2502", "150C2500")]
    [Arguments("1806696E6C696E65", "1806696E6C696E66")]
    [Arguments("1801671502", "1801671504")]
    [Arguments("1806696E6C696E6500", "1806696E6C696E65150200")]
    [Arguments("1806696E6C696E6500", "1806696E6C696E656C1C000000")]
    [Arguments("1806696E6C696E65", "1803757269")]
    [Arguments("0C2600", "0C2A00")]
    public async Task RejectsMalformedFile(string find, string replace)
    {
        const string wire = "1502193C480172150200350218016715025C0C26000000150C25021806696E6C696E65001600190C00";
        var footer = Convert.FromHexString(wire.Replace(find, replace, StringComparison.Ordinal));
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        await Assert.That(async () => await Parquet.ReadSchemaAsync(stream, default)).Throws<FormatException>();
    }
}
