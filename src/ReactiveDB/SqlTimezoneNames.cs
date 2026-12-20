// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Exposes the embedded IANA zone catalog at one statement instant.</summary>
/// <param name="instant">Captured UTC time.</param>
internal sealed class SqlTimezoneNames(DateTime instant) : ISqlSource
{
    /// <summary>Internal catalog relation name.</summary>
    private const string Relation = "information_schema.pg_timezone_names";

    /// <summary>Skips SQL strings and quoted identifiers when normalizing source calls.</summary>
    private static readonly Regex Source = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|(?<prefix>\\b(?:FROM|JOIN))\\s+(?:pg_catalog\\.)?pg_timezone_names\\b(?:\\s*\\(\\s*\\))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Shared column readers.</summary>
    private static readonly SqlMetadata Columns = new("name abbrev utc_offset is_dst");

    /// <summary>Normalizes catalog functions and captures their statement-local source.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="resolve">Original source resolver.</param>
    /// <param name="instant">Statement instant.</param>
    /// <returns>Rewritten query and resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) Prepare(string sql, Func<string, ISqlSource> resolve, DateTime instant)
    {
        if (!sql.Contains("pg_timezone_names", StringComparison.OrdinalIgnoreCase))
        {
            return (sql, resolve);
        }

        sql = Source.Replace(sql, static match => match.Groups["prefix"].Success ? $"{match.Groups["prefix"].Value} {Relation}" : match.Value);
        var source = new SqlTimezoneNames(instant);
        return (sql, name => name.Equals(Relation, StringComparison.OrdinalIgnoreCase) ? source : resolve(name));
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) =>
        Columns.Bind(SqlZoneRules.Names(SqlExtendedTemporal.EpochNanoseconds(instant)), statement, cancellationToken);
}
