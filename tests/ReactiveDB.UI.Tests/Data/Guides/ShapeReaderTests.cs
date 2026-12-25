// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data.Guides;

namespace ReactiveDB.UI.Tests.Data.Guides;

/// <summary>Reads shapes from text and bytes.</summary>
public sealed class ShapeReaderTests
{
    /// <summary>Valid texts and what they contain.</summary>
    private static readonly (string Text, string Shape)[] Texts =
    [
        ("POINT (1 2)", "Point 1 2"),
        ("point(1 2)", "Point 1 2"),
        ("SRID=4326;POINT (1.5 -2e1)", "Point 1.5 -20"),
        ("POINT Z (1 2 3)", "Point 1 2"),
        ("POINTZM (1 2 3 4)", "Point 1 2"),
        ("MULTIPOINT ((1 2), (3 4))", "Point 1 2, 3 4"),
        ("MULTIPOINT (1 2, 3 4)", "Point 1 2, 3 4"),
        ("LINESTRING (0 0, 1 1)", "Line 0 0, 1 1"),
        ("MULTILINESTRING ((0 0, 1 1), (2 2, 3 3))", "Line 0 0, 1 1; Line 2 2, 3 3"),
        ("POLYGON ((0 0, 4 0, 4 4, 0 0), (1 1, 2 1, 2 2, 1 1))", "Area 0 0, 4 0, 4 4, 0 0; Area 1 1, 2 2, 2 1, 1 1"),
        ("POLYGON ((0 0, 4 4, 4 0, 0 0))", "Area 0 0, 4 0, 4 4, 0 0"),
        ("MULTIPOLYGON (((0 0, 1 0, 1 1, 0 0)), ((5 5, 6 5, 6 6, 5 5)))", "Area 0 0, 1 0, 1 1, 0 0; Area 5 5, 6 5, 6 6, 5 5"),
        ("GEOMETRYCOLLECTION (POINT (1 2), LINESTRING (0 0, 1 1))", "Point 1 2; Line 0 0, 1 1"),
        ("POINT EMPTY", string.Empty),
        ("GEOMETRYCOLLECTION (POINT EMPTY, POINT (1 2))", "Point 1 2"),
    ];

    /// <summary>Texts that are no shapes.</summary>
    private static readonly string[] Others = [string.Empty, "Oslo", "POINT", "POINT (1)", "POINT (1 2", "POINT (1 2) x", "POINTS (1 2)", "LINESTRING (0 0, 1 1", "POLYGON (0 0, 1 1)", "EMPTY"];

    /// <summary>Texts are read completely or not at all, and rings run in the direction that keeps areas filled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsTexts()
    {
        foreach (var (text, shape) in Texts)
        {
            await Assert.That(Read(builder => WktReader.TryRead(text, builder))).IsEqualTo(shape).Because(text);
        }

        foreach (var text in Others)
        {
            await Assert.That(WktReader.TryRead(text, new())).IsFalse().Because(text);
        }
    }

    /// <summary>Both byte orders, heights and the number in front of values of MySQL are read.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadsBytes()
    {
        const string little = "0101000000000000000000F03F0000000000000040";
        const string big = "00000000013FF00000000000004000000000000000";
        const string height = "0101000080000000000000F03F00000000000000400000000000000840";
        const string iso = "01E9030000000000000000F03F00000000000000400000000000000840";
        const string system = "0101000020E6100000000000000000F03F0000000000000040";
        const string none = "0000000000000000";
        const string one = "000000000000F03F";
        const string lines = $"010500000001000000010200000002000000{none}{none}{one}{one}";
        foreach (var text in new[] { little, big, height, iso, system, $"E6100000{little}" })
        {
            await Assert.That(Read(builder => WkbReader.TryRead(Convert.FromHexString(text), builder))).IsEqualTo("Point 1 2").Because(text);
        }

        await Assert.That(Read(static builder => WkbReader.TryRead(Convert.FromHexString(lines), builder))).IsEqualTo("Line 0 0, 1 1");
        foreach (var text in new[] { string.Empty, "0101000000", $"{little}00", "0102000000FFFFFFFF", "0109000000", "FFD8FFE000104A46" })
        {
            await Assert.That(WkbReader.TryRead(Convert.FromHexString(text), new())).IsFalse().Because(text);
        }
    }

    /// <summary>Reads a shape.</summary>
    /// <param name="read">Reads into a builder.</param>
    /// <returns>Parts with their points.</returns>
    /// <exception cref="FormatException">The value is not a shape.</exception>
    private static string Read(Func<ShapeBuilder, bool> read)
    {
        var builder = new ShapeBuilder();
        if (!read(builder))
        {
            throw new FormatException("The value is not a shape.");
        }

        var shape = builder.Build(0);
        return string.Join("; ", Array.ConvertAll(shape?.Parts ?? [], part =>
        {
            var points = Array.ConvertAll(shape!.Points[part.Start..(part.Start + part.Count)], static point => string.Create(CultureInfo.InvariantCulture, $"{point.X} {point.Y}"));
            return $"{part.Kind} {string.Join(", ", points)}";
        }));
    }
}
