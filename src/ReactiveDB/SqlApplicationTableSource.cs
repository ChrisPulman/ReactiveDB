// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Exposes a bound application scan to the ordinary relational pipeline.</summary>
/// <param name="function">Captured table registration.</param>
/// <param name="arguments">Validated literal arguments.</param>
/// <param name="readArguments">Optional arguments evaluated for each dependent scan.</param>
internal sealed class SqlApplicationTableSource(ApplicationTableFunction function, object?[] arguments, Func<object?[]>? readArguments = null) : ISqlSource
{
    /// <inheritdoc/>
    public SqlResult Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken)
    {
        var scan = SqlApplicationPushdown.Plan(statement, function, arguments);
        SqlExplain.Field("scan", "application table");
        if (function.EstimatedRows is { } estimate)
        {
            SqlExplain.Field("scan_estimated_rows", estimate.ToString(System.Globalization.CultureInfo.InvariantCulture));
            SqlExplain.Field("scan_estimate_source", "declared");
        }

        var selectors = new Dictionary<string, Func<object?[], object?>>(StringComparer.OrdinalIgnoreCase);
        var aliases = readArguments is not null && statement.Groups["column"].Success ? SqlGrammar.Split(statement.Groups["column"].Value) : [];
        if (aliases.Length != 0 && aliases.Length != function.Columns.Count)
        {
            throw new FormatException("Application table column alias count does not match its declaration.");
        }

        foreach (var column in function.Columns)
        {
            var position = selectors.Count;
            var declaration = Declaration(column.Type);
            selectors.Add(aliases.Length == 0 ? column.Name : aliases[position], SqlDeclaredReader<object?[]>.Bind(row => row[position], declaration));
        }

        var rows = SqlApplicationRows.Read(function, scan, readArguments is null ? null : Read, cancellationToken);
        return SqlExtensions.Bind(rows, statement, selectors, cancellationToken);

        ApplicationTableScan Read() => SqlApplicationPushdown.Plan(statement, function, readArguments!());
    }

    /// <summary>Declares the columns of a registration without reading it.</summary>
    /// <param name="function">Captured table registration.</param>
    /// <returns>Empty read-only table with the declared columns.</returns>
    internal static SqlTable Describe(ApplicationTableFunction function)
    {
        var fields = new List<string>(function.Columns.Count);
        foreach (var column in function.Columns)
        {
            fields.Add($"{SqlQuotedNames.Encode(column.Name)} {Declaration(column.Type)}");
        }

        return new(string.Join(", ", fields)) { ReadOnly = true };
    }

    /// <summary>Describes the bound registration.</summary>
    /// <returns>Empty read-only table with the declared columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlTable Describe() => Describe(function);

    /// <summary>Maps a registered column type to its SQL type.</summary>
    /// <param name="type">Registered type.</param>
    /// <returns>SQL declaration.</returns>
    private static string Declaration(Type type) => Type.GetTypeCode(type) switch
    {
        TypeCode.Int32 => "INTEGER",
        TypeCode.Int64 => "BIGINT",
        TypeCode.Boolean => "BOOLEAN",
        TypeCode.Decimal => "DECIMAL",
        TypeCode.Double => "DOUBLE",
        _ => "VARCHAR",
    };
}
