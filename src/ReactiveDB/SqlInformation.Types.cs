// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Supported logical type catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Type catalog columns.</summary>
    private static readonly SqlMetadata TypesMetadata = new("type_name type_oid type_category type_size aliases definition");

    /// <summary>Canonical types and accepted aliases in stable identifier order.</summary>
    private static readonly string[] NativeTypes =
    [
        "TINYINT|numeric|1|INT1", "SMALLINT|numeric|2|INT2,INT16,SHORT", "INTEGER|numeric|4|INT,INT4,INT32,SIGNED",
        "BIGINT|numeric|8|INT8,INT64,LONG", "HUGEINT|numeric|16|INT128", "UHUGEINT|numeric|16|UINT128",
        "BIGNUM|numeric||", "UTINYINT|numeric|1|UINT8", "USMALLINT|numeric|2|UINT16", "UINTEGER|numeric|4|UINT32",
        "UBIGINT|numeric|8|UINT64", "REAL|numeric|4|FLOAT,FLOAT4", "DOUBLE|numeric|8|FLOAT8", "BOOLEAN|boolean|1|BOOL,LOGICAL",
        "VARCHAR|string||TEXT,STRING,CHAR,BPCHAR", "TYPE|type||", "JSON|string||", "INTERVAL|temporal||", "DATE|temporal||",
        "TIME WITH TIME ZONE|temporal||TIMETZ", "TIME|temporal||", "TIMESTAMP|temporal||DATETIME", "TIMESTAMP_S|temporal||",
        "TIMESTAMP_MS|temporal||", "TIMESTAMP_NS|temporal||", "TIMESTAMP WITH TIME ZONE|temporal||TIMESTAMPTZ",
        "UUID|identifier|16|", "BIT|binary||BITSTRING", "BLOB|binary||BINARY,VARBINARY,BYTEA", "DECIMAL|numeric||NUMERIC",
        "LIST|nested||", "ARRAY|nested||", "MAP|nested||", "STRUCT|nested||TUPLE", "UNION|nested||",
    ];

    /// <summary>Parses immutable row values once.</summary>
    private static readonly object?[][] NativeTypeRows = CreateNativeTypeRows();

    /// <summary>Indexes canonical names and aliases once.</summary>
    private static readonly Dictionary<string, int> NativeTypeIds = CreateNativeTypeIds();

    /// <summary>Finds a stable type identifier for a declaration.</summary>
    /// <param name="name">Type declaration.</param>
    /// <returns>Identifier, or null for unknown types.</returns>
    internal static int? NativeTypeId(string? name)
    {
        if (name is null)
        {
            return null;
        }

        var candidate = name.Trim();
        if (candidate.EndsWith(']'))
        {
            candidate = candidate.EndsWith("[]", StringComparison.Ordinal) ? "LIST" : "ARRAY";
        }

        var opening = candidate.IndexOf('(');
        if (opening >= 0)
        {
            candidate = candidate[..opening].TrimEnd();
        }

        return NativeTypeIds.TryGetValue(candidate, out var identity) ? identity : null;
    }

    /// <summary>Creates cached metadata rows.</summary>
    /// <returns>Private row storage with read-only aliases.</returns>
    private static object?[][] CreateNativeTypeRows()
    {
        var rows = new object?[NativeTypes.Length][];
        for (var index = 0; index < rows.Length; index++)
        {
            var fields = NativeTypes[index].Split('|');
            int? size = int.TryParse(fields[2], out var bytes) ? bytes : null;
            var aliases = Array.AsReadOnly(fields[3].Split(',', StringSplitOptions.RemoveEmptyEntries));
            rows[index] = [fields[0], index, fields[1], size, aliases, null];
        }

        return rows;
    }

    /// <summary>Creates the declaration identity index.</summary>
    /// <returns>Case-insensitive name lookup.</returns>
    private static Dictionary<string, int> CreateNativeTypeIds()
    {
        var identities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < NativeTypeRows.Length; index++)
        {
            var row = NativeTypeRows[index];
            identities.Add((string)row[0]!, index);
            foreach (var alias in (IReadOnlyList<string>)row[4]!)
            {
                identities.Add(alias, index);
            }
        }

        return identities;
    }

    /// <summary>Enumerates supported type definitions.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Type metadata rows.</returns>
    private IEnumerable<object?[]> TypesRows(CancellationToken token)
    {
        for (var index = 0; index < NativeTypeRows.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return (object?[])NativeTypeRows[index].Clone();
        }

        string[] names = [.. definitions.Types.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        foreach (var name in names)
        {
            token.ThrowIfCancellationRequested();
            var type = definitions.Types[name];
            yield return [SqlSchemaNames.Display(type.Name), type.Id, type.Labels.Length == 0 ? "alias" : "enum", null, Array.Empty<string>(), type.Definition];
        }
    }

    /// <summary>Describes named columns without treating their names as built-in types.</summary>
    /// <param name="column">Declared table column.</param>
    /// <param name="types">View column types.</param>
    /// <param name="index">Column ordinal.</param>
    /// <returns>Named or built-in type metadata.</returns>
    private SqlTypeInfo CatalogType(SqlColumn? column, string?[]? types, int index)
    {
        var declaration = column?.TypeName ?? types?[index];
        return declaration is not null && definitions.Types.TryGetValue(SqlNamedType.Key(declaration), out var named)
            ? new(SqlSchemaNames.Display(named.Name))
            : SqlTypeInfo.Field(column, types, index);
    }

    /// <summary>Resolves built-in and persistent named type identities.</summary>
    /// <param name="column">Declared table column.</param>
    /// <param name="types">View column types.</param>
    /// <param name="index">Column ordinal.</param>
    /// <param name="type">Described type.</param>
    /// <returns>A persistent named identity or built-in identifier.</returns>
    private object? CatalogTypeId(SqlColumn? column, string?[]? types, int index, in SqlTypeInfo type)
    {
        var declaration = column?.TypeName ?? types?[index];
        return declaration is not null && definitions.Types.TryGetValue(SqlNamedType.Key(declaration), out var named)
            ? named.Id
            : NativeTypeId(type.Name);
    }
}
