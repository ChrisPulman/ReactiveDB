// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Encodes schema-qualified relation names as single catalog keys.</summary>
/// <remarks>
/// Relations in <c>main</c> keep their plain name, so files written before schemas existed open unchanged.
/// Other relations are stored as <c>schema</c>, the separator and <c>name</c>. The separator is a word character,
/// so encoded names pass through the existing SQL grammar as one identifier.
/// </remarks>
internal static class SqlSchemaNames
{
    /// <summary>Connector punctuation (U+2040) joining a schema to an object name.</summary>
    internal const char Separator = '⁀';

    /// <summary>Connection-owned namespace for temporary objects.</summary>
    internal const string Temporary = "temp";

    /// <summary>Encoded prefix of temporary relations.</summary>
    internal const string TemporaryPrefix = "temp⁀";

    /// <summary>Builds the catalog key of an object.</summary>
    /// <param name="schema">Owning schema.</param>
    /// <param name="name">Object name.</param>
    /// <returns>Plain name in <c>main</c>, otherwise the encoded name.</returns>
    internal static string Key(string schema, string name) =>
        schema.Equals(SqlInformation.Schema, StringComparison.OrdinalIgnoreCase) ? name : $"{schema}{Separator}{name}";

    /// <summary>Splits a catalog key into its schema and object name.</summary>
    /// <param name="key">Catalog key.</param>
    /// <returns>Schema and name.</returns>
    internal static (string Schema, string Name) Split(string key)
    {
        var separator = key.IndexOf(Separator);
        return separator < 0 ? (SqlInformation.Schema, key) : (key[..separator], key[(separator + 1)..]);
    }

    /// <summary>Replaces the internal separator with a dot for diagnostics and catalog text.</summary>
    /// <param name="text">Key or stored SQL.</param>
    /// <returns>Readable text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Display(string text)
    {
        var words = text.Split(Separator);
        return string.Join('.', SqlQuotedNames.Decode(words));
    }

    /// <summary>Reads the written schema and relation names from a catalog key.</summary>
    /// <param name="key">The catalog key.</param>
    /// <returns>The written schema and relation names.</returns>
    internal static (string Schema, string Name) Present(string key)
    {
        var (schema, name) = Split(key);
        return (SqlQuotedNames.Decode(schema), SqlQuotedNames.Decode(name));
    }

    /// <summary>Tests whether a key belongs to the connection's temporary namespace.</summary>
    /// <param name="key">Catalog key.</param>
    /// <returns>Whether the relation is never persisted.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsTemporary(string key) => key.StartsWith(TemporaryPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Tests whether a key belongs to a schema.</summary>
    /// <param name="key">Catalog key.</param>
    /// <param name="schema">User schema.</param>
    /// <returns>Whether the key is inside the schema.</returns>
    internal static bool InSchema(string key, string schema) =>
        key.Length > schema.Length && key[schema.Length] == Separator && key.StartsWith(schema, StringComparison.OrdinalIgnoreCase);
}
