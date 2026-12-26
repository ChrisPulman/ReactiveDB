// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ReactiveDB.Shell;

namespace ReactiveDB.Tests;

/// <summary>Checks result formatting and export fidelity.</summary>
public sealed class ShellRendererTests
{
    /// <summary>Second row value and display width.</summary>
    private const int SecondValue = 2;

    /// <summary>Year used by temporal examples.</summary>
    private const int ExampleYear = 2026;

    /// <summary>Checks every supported text mode with headers, nulls and escaped text.</summary>
    /// <param name="mode">Output mode.</param>
    /// <param name="headers">Header setting.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("box", true)]
    [Arguments("box", false)]
    [Arguments("table", true)]
    [Arguments("table", false)]
    [Arguments("column", true)]
    [Arguments("column", false)]
    [Arguments("line", true)]
    [Arguments("list", true)]
    [Arguments("csv", true)]
    [Arguments("tabs", true)]
    [Arguments("markdown", true)]
    [Arguments("html", true)]
    [Arguments("insert", true)]
    public async Task TextModes(string mode, bool headers)
    {
        var output = Render(mode, headers, [Row("a,\"b\r\n|<", null), Row("tail", SecondValue)]);
        await Assert.That(output.Length).IsGreaterThan(0);
        await Assert.That(Render(mode, headers, [])).IsEqualTo(string.Empty);
    }

    /// <summary>Checks export modes ignore display limits and preserve escaping.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportContracts()
    {
        var rows = new[] { Row("a,\"b", null), Row("tail", SecondValue) };
        await Assert.That(Render("csv", true, rows)).IsEqualTo("name,value\n\"a,\"\"b\",NULL\ntail,2\n");
        await Assert.That(Render("list", false, rows)).IsEqualTo("a,\"b|NULL\ntail|2\n");
        await Assert.That(Render("tabs", false, rows)).IsEqualTo("a,\"b\tNULL\ntail\t2\n");
        await Assert.That(Render("markdown", false, [Row("|\r\n", "x")])).IsEqualTo("| \\|&#13;<br> | x |\n");
        await Assert.That(Render("html", false, [Row("<", "&")])).IsEqualTo("<table>\n<tr><td>&lt;</td><td>&amp;</td></tr>\n</table>\n");
        var writer = new StringWriter(CultureInfo.InvariantCulture);
        ShellRenderer.Render(writer, rows, new ShellRenderOptions { Mode = "csv", MaxRows = 1, Widths = [1], RowSeparator = "\n" });
        await Assert.That(writer.ToString()).IsEqualTo("\"a,\"\"b\",\ntail,2\n");
    }

    /// <summary>Checks limits and width truncation apply only to display formats.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DisplayLimits()
    {
        var writer = new StringWriter(CultureInfo.InvariantCulture);
        var options = new ShellRenderOptions { Mode = "column", Headers = true, Widths = [SecondValue, 0], MaxRows = 1, RowSeparator = "\n" };
        ShellRenderer.Render(writer, [Row("long", 1), Row("tail", SecondValue)], options);
        await Assert.That(writer.ToString()).IsEqualTo("na  value\n--  -----\nlo  1    \n");
        await Assert.That(Render("trash", false, [Row(1, SecondValue)])).IsEqualTo(string.Empty);
        await Assert.That(static () => Render("invalid", false, [])).Throws<ArgumentException>();
    }

    /// <summary>Checks JSON scalar types, lossless wide integer strings and empty results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task JsonContracts()
    {
        object?[] values =
        [
            null, true, false, (byte)1, (sbyte)-1, (short)-2, (ushort)2, 3, 4U, 5L, 6UL, (Int128)7, (UInt128)8,
            1.25M, 1.5F, 2.5D, float.NaN, double.PositiveInfinity, new byte[] { 1, SecondValue }, "quoted\"",
            new DateTime(ExampleYear, 1, 1, 0, 0, 0, DateTimeKind.Utc), new DateTimeOffset(ExampleYear, 1, 1, 0, 0, 0, TimeSpan.Zero),
            new DateOnly(ExampleYear, 1, 1), new object(),
        ];
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        foreach (var value in values)
        {
            rows.Add(Row(value, value));
        }

        var output = Render("json", false, rows);
        using var json = JsonDocument.Parse(output);
        await Assert.That(json.RootElement.GetArrayLength()).IsEqualTo(values.Length);
        await Assert.That(json.RootElement[9].GetProperty("name").GetString()).IsEqualTo("5");
        await Assert.That(json.RootElement[18].GetProperty("name").GetString()).IsEqualTo("AQI=");
        await Assert.That(Render("json", false, [])).IsEqualTo("[]\n");
        await Assert.That(Render("jsonlines", false, [])).IsEqualTo(string.Empty);
        var lines = Render("jsonlines", false, [Row(null, true), Row(SecondValue, "x")]);
        await Assert.That(lines).IsEqualTo("{\"name\":null,\"value\":true}\n{\"name\":2,\"value\":\"x\"}\n");
    }

    /// <summary>Checks generated INSERT statements quote their destination, columns and literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertContracts()
    {
        object?[] values = [null, true, false, new byte[] { 0, byte.MaxValue }, 12, (Int128)13, (UInt128)14, 1.5F, 2.5D, float.NaN, double.NegativeInfinity, "it's"];
        var row = new Dictionary<string, object?>();
        for (var index = 0; index < values.Length; index++)
        {
            row.Add($"c\"{index.ToString(CultureInfo.InvariantCulture)}", values[index]);
        }

        var writer = new StringWriter(CultureInfo.InvariantCulture);
        ShellRenderer.Render(writer, [row], new ShellRenderOptions { Mode = "insert", InsertTable = "t\"x", RowSeparator = "\n" });
        const string ExpectedStart = """
            INSERT INTO "t""x" ("c""0", "c""1", "c""2", "c""3", "c""4", "c""5", "c""6", "c""7", "c""8", "c""9", "c""10", "c""11")
            """;
        const string ExpectedValues = "VALUES (NULL, TRUE, FALSE, X'00FF', 12, 13, 14, 1.5, 2.5, 'NaN', '-Infinity', 'it''s');";
        await Assert.That(writer.ToString()).IsEqualTo($"{ExpectedStart} {ExpectedValues}\n");
    }

    /// <summary>Checks numeric INSERT literals and destination write failures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NumericLiteralsAndOutputFailure()
    {
        object[] numbers = [(byte)1, (sbyte)2, (short)3, (ushort)4, 5, 6U, 7L, 8UL, 9M];
        foreach (var number in numbers)
        {
            var expected = $"INSERT INTO \"result\" (\"name\", \"value\") VALUES ({Convert.ToString(number, CultureInfo.InvariantCulture)}, NULL);\n";
            await Assert.That(Render("insert", false, [Row(number, null)])).IsEqualTo(expected);
        }

        await Assert.That(static () => ShellRenderer.Render(new FailedWriter(), [Row(1, SecondValue)], new())).Throws<IOException>();
        await Assert.That(Render("list", false, [Row(DBNull.Value, DBNull.Value)])).IsEqualTo("|\n");
    }

    /// <summary>Creates a two-column test row.</summary>
    /// <param name="name">First value.</param>
    /// <param name="value">Second value.</param>
    /// <returns>Test row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(object? name, object? value) => new() { ["name"] = name, ["value"] = value };

    /// <summary>Renders a complete test result.</summary>
    /// <param name="mode">Output mode.</param>
    /// <param name="headers">Header flag.</param>
    /// <param name="rows">Rows.</param>
    /// <returns>Formatted result.</returns>
    private static string Render(string mode, bool headers, IReadOnlyList<IReadOnlyDictionary<string, object?>> rows)
    {
        var writer = new StringWriter(CultureInfo.InvariantCulture);
        ShellRenderer.Render(writer, rows, new ShellRenderOptions { Mode = mode, Headers = headers, NullValue = "NULL", RowSeparator = "\n" });
        return writer.ToString();
    }

    /// <summary>Simulates a broken output destination.</summary>
    [System.Diagnostics.DebuggerDisplay("Failed output")]
    private sealed class FailedWriter : StringWriter
    {
        /// <inheritdoc />
        /// <exception cref="IOException">The destination is closed.</exception>
        public override void Write(string? value) => throw new IOException("Closed output pipe.");
    }
}
