// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Immutable;
using System.Text;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Bounded geometry object interchange without reflection.</summary>
internal static class GeometryGeoJsonCodec
{
    /// <summary>Planar ordinate count.</summary>
    private const int PlanarOrdinates = 2;

    /// <summary>Elevated ordinate count.</summary>
    private const int ElevatedOrdinates = 3;

    /// <summary>Minimum closed ring positions.</summary>
    private const int MinimumRingPositions = 4;

    /// <summary>Maximum UTF-8 document size.</summary>
    private const int MaximumBytes = 16 * 1024 * 1024;

    /// <summary>Maximum object nesting.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Reads a geometry object.</summary>
    /// <param name="json">The json.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    /// <exception cref="ArgumentNullException">The argument is null.</exception>
    internal static ManagedGeometry Parse(string json, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(json);
        cancellationToken.ThrowIfCancellationRequested();
        if (Encoding.UTF8.GetByteCount(json) > MaximumBytes)
        {
            throw new FormatException("Geometry document is too large.");
        }

        try
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), new JsonReaderOptions { MaxDepth = MaximumDepth, AllowMultipleValues = true });
            using var document = JsonDocument.ParseValue(ref reader);
            if (reader.Read())
            {
                throw new FormatException("Trailing geometry data.");
            }

            return ReadGeometry(document.RootElement, cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new FormatException("Invalid geometry JSON.", exception);
        }
        catch (InvalidOperationException exception)
        {
            throw new FormatException("Invalid geometry member.", exception);
        }
        catch (KeyNotFoundException exception)
        {
            throw new FormatException("Missing geometry member.", exception);
        }
    }

    /// <summary>Writes a geometry object.</summary>
    /// <param name="geometry">The geometry.</param>
    /// <param name="cancellationToken">The cancellationToken.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    /// <exception cref="ArgumentNullException">The argument is null.</exception>
    internal static string Serialize(ManagedGeometry geometry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = MaximumDepth }))
        {
            WriteGeometry(writer, geometry, cancellationToken);
        }

        if (buffer.WrittenCount > MaximumBytes)
        {
            throw new FormatException("Geometry document is too large.");
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>Reads a typed object.</summary>
    /// <param name="element">The element.</param>
    /// <param name="token">The token.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static ManagedGeometry ReadGeometry(JsonElement element, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (element.ValueKind != JsonValueKind.Object
            || !element.TryGetProperty("type", out var type)
            || type.ValueKind != JsonValueKind.String
            || !Enum.TryParse<GeometryKind>(type.GetString(), out var kind)
            || !Enum.IsDefined(kind)
            || type.GetString() != kind.ToString())
        {
            throw new FormatException("Invalid geometry type.");
        }

        if (kind == GeometryKind.GeometryCollection)
        {
            var children = ImmutableArray.CreateBuilder<ManagedGeometry>();
            foreach (var child in element.GetProperty("geometries").EnumerateArray())
            {
                children.Add(ReadGeometry(child, token));
            }

            return new(kind, GeometryDimension.XY, [], children.ToImmutable());
        }

        return ReadCoordinates(kind, element.GetProperty("coordinates"), token);
    }

    /// <summary>Reads shape coordinate arrays.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="array">The array.</param>
    /// <param name="token">The token.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static ManagedGeometry ReadCoordinates(GeometryKind kind, JsonElement array, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (array.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Expected a coordinate array.");
        }

        return kind switch
        {
            GeometryKind.Point => array.GetArrayLength() == 0
                ? new(kind, GeometryDimension.XY, [], [])
                : ReadPoint(array),
            GeometryKind.LineString => ReadLine(array, token),
            _ => ReadChildren(kind, array, token),
        };
    }

    /// <summary>Reads a nonempty point.</summary>
    /// <param name="array">The array.</param>
    /// <returns>The decoded or encoded value.</returns>
    private static ManagedGeometry ReadPoint(JsonElement array)
    {
        var coordinate = ReadPosition(array, out var dimension);
        return new(GeometryKind.Point, dimension, [coordinate], []);
    }

    /// <summary>Reads a path.</summary>
    /// <param name="array">The array.</param>
    /// <param name="token">The token.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static ManagedGeometry ReadLine(JsonElement array, CancellationToken token)
    {
        var coordinates = ImmutableArray.CreateBuilder<GeometryCoordinate>();
        var dimension = GeometryDimension.XY;
        foreach (var position in array.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            var coordinate = ReadPosition(position, out var layout);
            if (coordinates.Count != 0 && dimension != layout)
            {
                throw new FormatException("Coordinate dimensions differ.");
            }

            dimension = layout;
            coordinates.Add(coordinate);
        }

        if (coordinates.Count == 1)
        {
            throw new FormatException("A line requires two positions.");
        }

        return new(GeometryKind.LineString, dimension, coordinates.ToImmutable(), []);
    }

    /// <summary>Reads rings or shape components.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="array">The array.</param>
    /// <param name="token">The token.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static ManagedGeometry ReadChildren(GeometryKind kind, JsonElement array, CancellationToken token)
    {
        var children = ImmutableArray.CreateBuilder<ManagedGeometry>();
        var dimension = GeometryDimension.XY;
        var childKind = kind switch
        {
            GeometryKind.MultiPoint => GeometryKind.Point,
            GeometryKind.MultiPolygon => GeometryKind.Polygon,
            _ => GeometryKind.LineString,
        };
        foreach (var child in array.EnumerateArray())
        {
            var geometry = ReadCoordinates(childKind, child, token);
            ValidateRing(kind, geometry);
            if (children.Count != 0 && dimension != geometry.Dimension)
            {
                throw new FormatException("Coordinate dimensions differ.");
            }

            dimension = geometry.Dimension;
            children.Add(geometry);
        }

        return new(kind, dimension, [], children.ToImmutable());
    }

    /// <summary>Validates a polygon ring.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="geometry">The geometry.</param>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static void ValidateRing(GeometryKind kind, ManagedGeometry geometry)
    {
        if (kind == GeometryKind.Polygon && !geometry.IsEmpty
            && (geometry.Coordinates.Length < MinimumRingPositions || geometry.Coordinates[0] != geometry.Coordinates[^1]))
        {
            throw new FormatException("Polygon rings must be closed with four positions.");
        }
    }

    /// <summary>Reads a finite two or three ordinate position.</summary>
    /// <param name="position">The position.</param>
    /// <param name="dimension">The dimension.</param>
    /// <returns>The decoded or encoded value.</returns>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static GeometryCoordinate ReadPosition(JsonElement position, out GeometryDimension dimension)
    {
        var count = position.GetArrayLength();
        if (count is not (PlanarOrdinates or ElevatedOrdinates))
        {
            throw new FormatException("Positions require two or three ordinates.");
        }

        var x = position[0].GetDouble();
        var y = position[1].GetDouble();
        var z = count == ElevatedOrdinates ? position[2].GetDouble() : 0;
        if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
        {
            throw new FormatException("Ordinates must be finite.");
        }

        dimension = count == ElevatedOrdinates ? GeometryDimension.XYZ : GeometryDimension.XY;
        return new(x, y, z, 0);
    }

    /// <summary>Writes a typed object.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="token">The token.</param>
    private static void WriteGeometry(Utf8JsonWriter writer, ManagedGeometry geometry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        writer.WriteStartObject();
        writer.WriteString("type", geometry.Kind.ToString());
        writer.WritePropertyName(geometry.Kind == GeometryKind.GeometryCollection ? "geometries" : "coordinates");
        if (geometry.Kind == GeometryKind.GeometryCollection)
        {
            writer.WriteStartArray();
            foreach (var child in geometry.Children)
            {
                WriteGeometry(writer, child, token);
            }

            writer.WriteEndArray();
        }
        else
        {
            WriteCoordinates(writer, geometry, token);
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes nested position arrays.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="geometry">The geometry.</param>
    /// <param name="token">The token.</param>
    /// <exception cref="FormatException">Geometry data is invalid or unsupported.</exception>
    private static void WriteCoordinates(Utf8JsonWriter writer, ManagedGeometry geometry, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (geometry.Dimension is GeometryDimension.XYM or GeometryDimension.XYZM)
        {
            throw new FormatException("GeoJSON does not define measured positions.");
        }

        writer.WriteStartArray();
        if (geometry.Kind == GeometryKind.Point && !geometry.Coordinates.IsEmpty)
        {
            WritePosition(writer, geometry.Coordinates[0], geometry.Dimension);
        }
        else
        {
            foreach (var coordinate in geometry.Coordinates)
            {
                token.ThrowIfCancellationRequested();
                writer.WriteStartArray();
                WritePosition(writer, coordinate, geometry.Dimension);
                writer.WriteEndArray();
            }

            foreach (var child in geometry.Children)
            {
                WriteCoordinates(writer, child, token);
            }
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes finite ordinates.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="coordinate">The coordinate.</param>
    /// <param name="dimension">The dimension.</param>
    private static void WritePosition(Utf8JsonWriter writer, in GeometryCoordinate coordinate, GeometryDimension dimension)
    {
        writer.WriteNumberValue(coordinate.X);
        writer.WriteNumberValue(coordinate.Y);
        if (dimension == GeometryDimension.XYZ)
        {
            writer.WriteNumberValue(coordinate.Z);
        }
    }
}
