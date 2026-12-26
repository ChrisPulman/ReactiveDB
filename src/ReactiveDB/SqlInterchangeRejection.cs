// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Produces deterministic diagnostics for interchange and connector syntax that this build does not provide.</summary>
internal static class SqlInterchangeRejection
{
    /// <summary>Recognizes transfer and attachment statements that are outside the supported statement set.</summary>
    private static readonly Regex UnsupportedStatement = new(
        @"\A\s*(?<kind>COPY|EXPORT\s+DATABASE|IMPORT\s+DATABASE|ATTACH|DETACH)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Maps known external table functions to the capability that would be required.</summary>
    private static readonly FrozenDictionary<string, string> TableFunctions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["read_csv"] = string.Empty,
        ["read_csv_auto"] = string.Empty,
        ["read_json"] = string.Empty,
        ["read_json_auto"] = string.Empty,
        ["read_ndjson"] = string.Empty,
        ["read_json_objects"] = string.Empty,
        ["read_ndjson_objects"] = string.Empty,
        ["read_text"] = string.Empty,
        ["read_blob"] = string.Empty,
        ["read_parquet"] = string.Empty,
        ["parquet_metadata"] = string.Empty,
        ["parquet_schema"] = string.Empty,
        ["parquet_file_metadata"] = string.Empty,
        ["parquet_kv_metadata"] = string.Empty,
        ["read_avro"] = "avro",
        ["read_orc"] = "orc",
        ["read_xlsx"] = "excel",
        ["iceberg_scan"] = "iceberg",
        ["delta_scan"] = "delta",
        ["postgres_scan"] = "postgres",
        ["mysql_scan"] = "mysql",
        ["sqlite_scan"] = "sqlite",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Creates the diagnostic for a statement that matched no supported command.</summary>
    /// <param name="text">The normalized statement text.</param>
    /// <returns>A capability diagnostic for known interchange statements, otherwise the generic format error.</returns>
    internal static Exception Statement(string text)
    {
        var match = UnsupportedStatement.Match(text);
        if (!match.Success)
        {
            return new FormatException("Expected one table, sequence, view, index or row mutation statement.");
        }

        var kind = string.Join(' ', match.Groups["kind"].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        return new NotSupportedException(kind is "ATTACH" or "DETACH"
            ? $"InterchangeUnsupported: {kind} is not available in this build; transfer data through caller-supplied streams and the managed import and export APIs."
            : $"InterchangeUnsupported: {kind} is not available until the host grants a file transfer root (FileTransferRoot); otherwise transfer data through caller-supplied streams.");
    }

    /// <summary>Creates the diagnostic for an unknown table function.</summary>
    /// <param name="name">The lower-case function name.</param>
    /// <returns>A capability diagnostic for known external sources, otherwise the generic format error.</returns>
    /// <exception cref="FormatException">The name belongs to the application namespace.</exception>
    internal static Exception TableFunction(string name)
    {
        if (!TableFunctions.TryGetValue(name, out var capability))
        {
            RequireExtension(name, true);
            return new FormatException("Unsupported table function.");
        }

        return capability.Length == 0
            ? new NotSupportedException(
                $"InterchangeUnsupported: {name} does not open paths or URLs from ordinary SQL; query local files with QueryFilesSqlAsync and a file transfer root, "
                + "or bind a caller-supplied stream through the managed query adapter.")
            : new NotSupportedException($"ExtensionNotBundled: {name} requires the '{capability}' capability, which is not part of this build.");
    }

    /// <summary>Rejects a function from a reserved extension namespace that no active extension provides.</summary>
    /// <param name="name">Function name.</param>
    /// <param name="spatial">Whether the spatial extension is active.</param>
    /// <exception cref="FormatException">The statement cannot use the function.</exception>
    internal static void RequireExtension(string name, bool spatial)
    {
        if (name.StartsWith("app_", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException(
                $"ExtensionNotBundled: no active extension provides {name}; register an extension that contains it when you create the database, then run LOAD for that extension.");
        }

        if (!spatial && name.StartsWith("ST_", StringComparison.Ordinal))
        {
            throw new FormatException($"ExtensionNotLoaded: {name} requires the 'spatial' extension, which is not active for this statement; run LOAD spatial first.");
        }
    }
}
