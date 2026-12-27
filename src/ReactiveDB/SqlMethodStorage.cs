// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Encodes spatial, vector and collated index declarations. The structures are rebuilt from rows.</summary>
internal static class SqlMethodStorage
{
    /// <summary>Property that identifies a declaration.</summary>
    internal const string Tag = "$index";

    /// <summary>Declaration format.</summary>
    private const int FormatVersion = 1;

    /// <summary>Stored index name.</summary>
    private const string NameProperty = "name";

    /// <summary>Stored access method.</summary>
    private const string MethodProperty = "method";

    /// <summary>Stored column.</summary>
    private const string ColumnProperty = "column";

    /// <summary>Stored structure or data version.</summary>
    private const string VersionProperty = "version";

    /// <summary>Stored comparison policy.</summary>
    private const string CollationProperty = "collation";

    /// <summary>Stored vector metric.</summary>
    private const string MetricProperty = "metric";

    /// <summary>Stored link count.</summary>
    private const string LinksProperty = "m";

    /// <summary>Stored construction breadth.</summary>
    private const string ConstructionProperty = "ef_construction";

    /// <summary>Stored search breadth.</summary>
    private const string SearchProperty = "ef_search";

    /// <summary>Stored declared recall.</summary>
    private const string RecallProperty = "recall";

    /// <summary>Stored seed.</summary>
    private const string SeedProperty = "seed";

    /// <summary>Writes a declaration.</summary>
    /// <param name="writer">Destination index array.</param>
    /// <param name="definition">Declaration.</param>
    internal static void Write(Utf8JsonWriter writer, SqlMethodDefinition definition)
    {
        writer.WriteStartObject();
        writer.WriteNumber(Tag, FormatVersion);
        writer.WriteString(NameProperty, definition.Name);
        writer.WriteString(MethodProperty, definition.Method);
        writer.WriteString(ColumnProperty, definition.Column);
        writer.WriteString(VersionProperty, definition.Version);
        if (definition.Collation is { } collation)
        {
            writer.WriteString(CollationProperty, collation.Name);
        }

        if (definition.Vector is { } vector)
        {
            writer.WriteString(MetricProperty, vector.MetricName);
            writer.WriteNumber(LinksProperty, vector.Links);
            writer.WriteNumber(ConstructionProperty, vector.ConstructionBreadth);
            writer.WriteNumber(SearchProperty, vector.SearchBreadth);
            writer.WriteNumber(RecallProperty, vector.Recall);
            writer.WriteNumber(SeedProperty, vector.Seed);
        }

        writer.WriteEndObject();
    }

    /// <summary>Restores a stored index without building its derived structures.</summary>
    /// <param name="table">Recovered table.</param>
    /// <param name="item">Stored object with the tag.</param>
    /// <param name="token">Recovery cancellation.</param>
    /// <exception cref="InvalidDataException">The declaration is malformed, repeated or does not fit the table.</exception>
    internal static void Restore(SqlTable table, JsonElement item, CancellationToken token)
    {
        var definition = Read(item);
        if (Array.Exists(table.Methods, method => method.Definition.Name.Equals(definition.Name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException($"Duplicate stored index '{SqlQuotedNames.Decode(definition.Name)}'.");
        }

        try
        {
            table.AddMethod(definition, false, token);
        }
        catch (FormatException error)
        {
            throw new InvalidDataException($"Invalid stored index '{SqlQuotedNames.Decode(definition.Name)}'. {error.Message}", error);
        }
    }

    /// <summary>Reads and validates a declaration.</summary>
    /// <param name="item">Stored object with the tag.</param>
    /// <returns>Declaration.</returns>
    /// <exception cref="InvalidDataException">The declaration is malformed or uses an unknown format or method.</exception>
    internal static SqlMethodDefinition Read(JsonElement item)
    {
        try
        {
            if (item.GetProperty(Tag).GetInt32() != FormatVersion)
            {
                throw new InvalidDataException("Unsupported index declaration format.");
            }

            var method = Text(item, MethodProperty);
            return new(
                Text(item, NameProperty),
                method,
                Text(item, ColumnProperty),
                Text(item, VersionProperty),
                method == SqlMethodDefinition.Collated ? SqlCollation.Parse(Text(item, CollationProperty)) : null,
                method == SqlMethodDefinition.Neighbor ? ReadVector(item) : null);
        }
        catch (Exception error) when (error is FormatException or InvalidOperationException or KeyNotFoundException)
        {
            throw new InvalidDataException($"Invalid stored index declaration. {error.Message}", error);
        }
    }

    /// <summary>Reads a nonempty string.</summary>
    /// <param name="item">Stored object.</param>
    /// <param name="property">Property name.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException">The text is empty.</exception>
    private static string Text(JsonElement item, string property) =>
        item.GetProperty(property).GetString() is { Length: > 0 } text ? text : throw new FormatException($"Missing index property '{property}'.");

    /// <summary>Reads vector parameters.</summary>
    /// <param name="item">Stored object.</param>
    /// <returns>Validated parameters.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlVectorOptions ReadVector(JsonElement item) => new SqlVectorOptions(
        SqlVectorOptions.ParseMetric(Text(item, MetricProperty)),
        item.GetProperty(LinksProperty).GetInt32(),
        item.GetProperty(ConstructionProperty).GetInt32(),
        item.GetProperty(SearchProperty).GetInt32(),
        item.GetProperty(RecallProperty).GetDecimal(),
        item.GetProperty(SeedProperty).GetInt32()).Validate();
}
