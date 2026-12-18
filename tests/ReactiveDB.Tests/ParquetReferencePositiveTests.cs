// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies valid reference annotations using independent compact metadata.</summary>
public sealed class ParquetReferencePositiveTests
{
    /// <summary>File logical annotation tag.</summary>
    private const int FileTag = 19;

    /// <summary>Finite vector logical annotation tag.</summary>
    private const int VectorTag = 20;

    /// <summary>Reads independently encoded valid vector element schemas.</summary>
    /// <param name="element">The compact element structure.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("150025001807656C656D656E7400")]
    [Arguments("150225001807656C656D656E7400")]
    [Arguments("150425001807656C656D656E7400")]
    [Arguments("150825001807656C656D656E7400")]
    [Arguments("150A25001807656C656D656E7400")]
    [Arguments("150225001807656C656D656E746CAC132011000000")]
    [Arguments("150225001807656C656D656E746CAC132012000000")]
    [Arguments("150425001807656C656D656E746CAC134011000000")]
    [Arguments("150425001807656C656D656E746CAC134012000000")]
    [Arguments("150225001807656C656D656E746C5C15041512000000")]
    [Arguments("150425001807656C656D656E746C5C15041512000000")]
    [Arguments("150E150825001807656C656D656E746C5C15041512000000")]
    [Arguments("150E150425001807656C656D656E746CFC000000")]
    public async Task ReadsValidVectorElements(string element)
    {
        const string prefix = "1502194C480172150200350218016715025C0C281506000000350418046C697374150200";
        await VerifyAsync($"{prefix}{element}1600190C00", VectorTag, "FiniteVectorType(num_elements=3)");
    }

    /// <summary>Reads string, binary, and integer fields of a file reference.</summary>
    /// <param name="field">The independently encoded optional field.</param>
    /// <returns>The verification task.</returns>
    [Test]
    [Arguments("150C250218037572696C1C000000")]
    [Arguments("150C2502180C636F6E74656E745F747970656C1C000000")]
    [Arguments("150C25021808636865636B73756D6C1C000000")]
    [Arguments("150C25021803757269250000")]
    [Arguments("150C2502180C636F6E74656E745F74797065250000")]
    [Arguments("150C25021808636865636B73756D250000")]
    [Arguments("150C25021806696E6C696E6500")]
    [Arguments("1504250218066F666673657400")]
    [Arguments("15042502180473697A6500")]
    public async Task ReadsValidFileFields(string field)
    {
        const string prefix = "1502193C480172150200350218016715025C0C26000000";
        await VerifyAsync($"{prefix}{field}1600190C00", FileTag, "FileType()");
    }

    /// <summary>Checks both schema entry points against a raw footer.</summary>
    /// <param name="wire">The compact metadata.</param>
    /// <param name="tag">The expected annotation tag.</param>
    /// <param name="label">The expected query label.</param>
    /// <returns>The verification task.</returns>
    private static async Task VerifyAsync(string wire, int tag, string label)
    {
        var footer = Convert.FromHexString(wire);
        await using var stream = new MemoryStream();
        stream.Write("PAR1"u8);
        stream.Write(footer);
        var length = new byte[sizeof(int)];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(length, footer.Length);
        stream.Write(length);
        stream.Write("PAR1"u8);
        var schema = await Parquet.ReadSchemaAsync(stream, default);
        await Assert.That(schema[1].LogicalType).IsEqualTo(tag);
        var count = 0;
        await foreach (var row in Parquet.QuerySchemaAsync(stream, "SELECT logical_type FROM parquet_schema('input') WHERE name = 'g'", default))
        {
            await Assert.That(row["logical_type"]).IsEqualTo(label);
            count++;
        }

        await Assert.That(count).IsEqualTo(1);
    }
}
