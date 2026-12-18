// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Validates immutable logical type declarations.</summary>
public sealed class SqlLogicalTypeTests
{
    /// <summary>Canonical integer name.</summary>
    private const string IntegerName = "INTEGER";

    /// <summary>Default temporal resolution.</summary>
    private const string Microsecond = "MICROSECOND";

    /// <summary>Checks recursive declarations and exposed metadata.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task NestedMetadata()
    {
        const int expectedLength = 4;
        const int expectedPrecision = 12;
        const int expectedScale = 2;
        var type = SqlLogicalType.Parse(" struct (a numeric(12,2), \"a b\" map(int, varchar[]), \"q\"\"x\" union(i int, s text))[4][] ");
        await Assert.That(type.Name).IsEqualTo("STRUCT(\"a\" DECIMAL(12,2), \"a b\" MAP(INTEGER, VARCHAR[]), \"q\"\"x\" UNION(\"i\" INTEGER, \"s\" VARCHAR))[4][]");
        await Assert.That(type.BaseName).IsEqualTo("LIST");
        var array = type.Children[0];
        await Assert.That(array.ArrayLength).IsEqualTo(expectedLength);
        await Assert.That(array.BaseName).IsEqualTo("ARRAY");
        var structure = array.Children[0];
        await Assert.That(structure.FieldNames[2]).IsEqualTo("q\"x");
        await Assert.That(structure.Children[0].Precision).IsEqualTo(expectedPrecision);
        await Assert.That(structure.Children[0].Scale).IsEqualTo(expectedScale);
        await Assert.That(structure.Children[1].Precision).IsNull();
        await Assert.That(SqlLogicalType.Parse(type.Name)).IsEqualTo(type);
        await Assert.That(type.ToString()).IsEqualTo(type.Name);
    }

    /// <summary>Checks scalar aliases, resolutions and equality.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ScalarMetadata()
    {
        foreach (var declaration in new[]
        {
            IntegerName,
            "INT1",
            "SHORT",
            "LONG",
            "BOOL",
            "STRING",
            "REAL",
            "FLOAT8",
            "DATETIME",
            "TIMESTAMPTZ",
            "TIMETZ",
            "BINARY",
            "DECIMAL",
            "DECIMAL(7)",
            "TIME WITHOUT TIME ZONE",
            "TIME WITH TIME ZONE",
            "TIMESTAMP WITH TIME ZONE",
            "LIST(INT)",
            "TUPLE(INT, TEXT)",
            "\"NULL\"",
        })
        {
            var type = SqlLogicalType.Parse(declaration);
            await Assert.That(SqlLogicalType.Parse(type.Name)).IsEqualTo(type);
        }

        foreach (var pair in new[]
        {
            ("TIMESTAMP_S",
            "SECOND"),
            ("TIMESTAMP_MS",
            "MILLISECOND"),
            ("TIMESTAMP_NS",
            "NANOSECOND"),
            ("TIMESTAMP",
            Microsecond),
            ("TIMESTAMPTZ",
            Microsecond),
            ("TIME",
            Microsecond),
            ("TIMETZ",
            Microsecond),
        })
        {
            await Assert.That(SqlLogicalType.Parse(pair.Item1).TemporalUnit).IsEqualTo(pair.Item2);
        }

        var integer = SqlLogicalType.Parse("int");
        await Assert.That(integer.TemporalUnit).IsNull();
        await Assert.That(integer.Equals((object)SqlLogicalType.Parse("integer"))).IsTrue();
        await Assert.That(integer.Equals((object)IntegerName)).IsFalse();
        await Assert.That(SqlLogicalType.Parse("int").Equals((SqlLogicalType?)null)).IsFalse();
        await Assert.That(integer.Equals(SqlLogicalType.Parse("TEXT"))).IsFalse();
        await Assert.That(integer.GetHashCode()).IsEqualTo(SqlLogicalType.Parse(IntegerName).GetHashCode());
    }

    /// <summary>Rejects malformed, ambiguous and excessive declarations.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InvalidDeclarations()
    {
        const int maximumDepth = 128;
        var excessive = $"{string.Concat(Enumerable.Repeat("LIST(", maximumDepth))}INT{new string(')', maximumDepth)}";
        foreach (var declaration in new[]
        {
            string.Empty,
            " ",
            "UNKNOWN",
            "1int",
            "@",
            "int tail",
            "int(2)",
            "DECIMAL(0)",
            "DECIMAL(39)",
            "DECIMAL(2,3)",
            "DECIMAL(-1)",
            "DECIMAL(99999999999999)",
            "DECIMAL(2,)",
            "DECIMAL(2",
            "int[0]",
            "int[2",
            "int[-2]",
            "MAP(INT)",
            "MAP(INT,INT,INT)",
            "LIST(INT,INT)",
            "STRUCT()",
            "STRUCT(a INT,A TEXT)",
            "STRUCT(a)",
            "UNION()",
            "TUPLE(INT,)",
            "TIME WITH WRONG ZONE",
            "TIME WITH TIME WRONG",
            "TIMESTAMP RANDOM",
            "\"unterminated",
            "STRUCT(\"unterminated INT)", excessive,
        })
        {
            await Assert.That(() => SqlLogicalType.Parse(declaration)).Throws<FormatException>();
        }

        await Assert.That(static () => SqlLogicalType.Parse(null!)).Throws<ArgumentNullException>();
    }
}
