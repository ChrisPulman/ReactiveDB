// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Persistent user schemas and SQL macros at one commit boundary.</summary>
/// <param name="Schemas">User schema names, excluding the built-in schemas.</param>
/// <param name="Macros">SQL macros by name.</param>
internal sealed record SqlDefinitions(ImmutableHashSet<string> Schemas, ImmutableDictionary<string, SqlMacro> Macros)
{
    /// <summary>Catalog key prefix of a stored schema entry. Earlier readers reject the entry instead of misreading it.</summary>
    internal const string SchemaEntry = "\0schema";

    /// <summary>Catalog key prefix of a stored macro entry.</summary>
    internal const string MacroEntry = "\0macro";

    /// <summary>Gets the state of a database without user schemas or macros.</summary>
    internal static SqlDefinitions Empty { get; } = new(
        ImmutableHashSet.Create<string>(StringComparer.OrdinalIgnoreCase),
        ImmutableDictionary.Create<string, SqlMacro>(StringComparer.OrdinalIgnoreCase));

    /// <summary>Gets database-local macros that shadow persisted definitions and never enter a journal or checkpoint.</summary>
    internal ImmutableDictionary<string, SqlMacro> TemporaryMacros { get; init; } = ImmutableDictionary.Create<string, SqlMacro>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets a value indicating whether the catalog holds a temporary relation. It is never stored, because temporary relations are not persisted.</summary>
    internal bool HasTemporary { get; init; }

    /// <summary>Gets a value indicating whether the catalog has no user schema or macro, so it can be stored in the oldest payload versions.</summary>
    internal bool IsEmpty => Schemas.IsEmpty && Macros.IsEmpty;

    /// <summary>Writes schema and macro changes as reserved catalog entries.</summary>
    /// <param name="writer">Checkpoint or journal writer.</param>
    /// <param name="before">Previous definitions.</param>
    /// <param name="after">Committed definitions.</param>
    internal static void Write(Utf8JsonWriter writer, SqlDefinitions before, SqlDefinitions after)
    {
        if (ReferenceEquals(before, after))
        {
            return;
        }

        foreach (var schema in before.Schemas.Except(after.Schemas))
        {
            WriteEntry(writer, SchemaEntry, schema, null);
        }

        foreach (var schema in after.Schemas.Except(before.Schemas))
        {
            WriteEntry(writer, SchemaEntry, schema, schema);
        }

        foreach (var name in before.Macros.Keys)
        {
            if (!after.Macros.ContainsKey(name))
            {
                WriteEntry(writer, MacroEntry, name, null);
            }
        }

        foreach (var (name, macro) in after.Macros)
        {
            if (!before.Macros.TryGetValue(name, out var previous) || !ReferenceEquals(previous, macro))
            {
                WriteEntry(writer, MacroEntry, name, macro.Definition);
            }
        }
    }

    /// <summary>Tests whether a stored entry is a reserved schema or macro entry, whose key starts with NUL.</summary>
    /// <param name="entry">Stored entry.</param>
    /// <returns>Whether the entry is reserved.</returns>
    internal static bool IsEntry(JsonElement entry) => entry[0].ValueKind == JsonValueKind.String && entry[0].GetString()!.StartsWith('\0');

    /// <summary>Tests whether a schema can hold persistent relations.</summary>
    /// <param name="schema">Schema name.</param>
    /// <returns>Whether the schema is <c>main</c> or a user schema.</returns>
    internal bool HasSchema(string schema) => schema.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase) || Schemas.Contains(schema);

    /// <summary>Applies one reserved catalog entry.</summary>
    /// <param name="entry">Stored entry.</param>
    /// <returns>Updated definitions.</returns>
    /// <exception cref="InvalidDataException">Unknown entry kind.</exception>
    internal SqlDefinitions Read(JsonElement entry)
    {
        var kind = entry[0].GetString();
        var name = RecoveryContent.Text(entry[1]);
        const int removal = 2;
        var removed = entry.GetArrayLength() == removal;
        return kind switch
        {
            SchemaEntry => this with { Schemas = removed ? Schemas.Remove(name) : Schemas.Add(name) },
            MacroEntry => ReadMacro(name, removed ? null : RecoveryContent.Text(entry[2])),
            _ => throw new InvalidDataException("Unknown reserved catalog entry."),
        };
    }

    /// <summary>Writes one reserved entry.</summary>
    /// <param name="writer">Destination.</param>
    /// <param name="kind">Reserved key.</param>
    /// <param name="name">Object name.</param>
    /// <param name="definition">Stored definition, or null for removal.</param>
    private static void WriteEntry(Utf8JsonWriter writer, string kind, string name, string? definition)
    {
        writer.WriteStartArray();
        writer.WriteStringValue(kind);
        writer.WriteStringValue(name);
        if (definition is not null)
        {
            writer.WriteStringValue(definition);
        }

        writer.WriteEndArray();
    }

    /// <summary>Restores a permanent macro only when its key and owning schema agree with the definition.</summary>
    /// <param name="key">Persisted catalog key.</param>
    /// <param name="definition">Creation statement, or null for removal.</param>
    /// <returns>Updated permanent definitions.</returns>
    /// <exception cref="InvalidDataException">The entry names a temporary, missing, or inconsistent schema or macro.</exception>
    /// <exception cref="FormatException">The stored text is not a permanent macro definition.</exception>
    private SqlDefinitions ReadMacro(string key, string? definition)
    {
        var (schema, name) = SqlSchemaNames.Split(key);
        if (SqlSchemaNames.IsTemporary(key))
        {
            throw new InvalidDataException("Temporary macros cannot be recovered from persistent storage.");
        }

        if (definition is null)
        {
            return this with { Macros = Macros.Remove(key) };
        }

        var match = SqlMacro.Match(definition);
        if (match is null || !match.Groups["body"].Success || match.Groups["temporary"].Success)
        {
            throw new FormatException("Expected a macro definition.");
        }

        var macro = SqlMacro.Create(match);
        var declaredSchema = match.Groups[nameof(schema)].Success ? match.Groups[nameof(schema)].Value : SqlInformation.Schema;
        if (!HasSchema(schema) || !name.Equals(macro.Name, StringComparison.OrdinalIgnoreCase)
            || !key.Equals(SqlSchemaNames.Key(declaredSchema, macro.Name), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Stored macro key does not match an existing schema and its definition.");
        }

        return this with { Macros = Macros.SetItem(key, macro) };
    }
}
