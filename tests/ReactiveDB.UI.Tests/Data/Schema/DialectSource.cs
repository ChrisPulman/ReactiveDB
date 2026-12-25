// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>A database in which generated statements run, with a catalog reader that does not depend on the application.</summary>
/// <param name="Dialect">Dialect under test.</param>
/// <param name="Schema">Schema that holds the test tables.</param>
/// <param name="Run">Runs a complete script.</param>
/// <param name="Query">Runs a query and reads its rows.</param>
/// <param name="Read">Reads one table from the catalog, or null when it does not exist.</param>
internal sealed record DialectSource(
    ISqlDialect Dialect,
    string Schema,
    Func<string, Task> Run,
    Func<string, Task<List<object?[]>>> Query,
    Func<CatalogItem, Task<TableModel?>> Read)
{
    /// <summary>Gets the ordinary whole number type.</summary>
    internal string Integer { get; init; } = "INTEGER";

    /// <summary>Gets the large whole number type.</summary>
    internal string Long { get; init; } = "BIGINT";

    /// <summary>Gets the text type before its length.</summary>
    internal string Text { get; init; } = "VARCHAR";

    /// <summary>Gets the type of prices.</summary>
    internal string Price { get; init; } = "DECIMAL(10,2)";

    /// <summary>Gets the type of dates with a time.</summary>
    internal string Timestamp { get; init; } = "TIMESTAMP";

    /// <summary>Gets the type of truth values.</summary>
    internal string Boolean { get; init; } = "boolean";

    /// <summary>Gets another schema that exists, or null.</summary>
    internal string? OtherSchema { get; init; }

    /// <summary>Gets a value indicating whether names of keys can be read from the catalog.</summary>
    internal bool HasKeyNames { get; init; } = true;

    /// <summary>Gets a value indicating whether the source keeps the names of primary keys.</summary>
    internal bool HasPrimaryNames { get; init; } = true;

    /// <summary>Gets a value indicating whether names of checks and references can be read from the catalog.</summary>
    internal bool HasCheckNames { get; init; } = true;

    /// <summary>Creates a catalog entry in the test schema.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>The entry.</returns>
    internal CatalogItem Table(string name) => new(CatalogKind.Table, name, Schema);

    /// <summary>Reports whether the source supports a feature.</summary>
    /// <param name="feature">Feature.</param>
    /// <returns>Whether it does.</returns>
    internal bool Has(DialectFeatures feature) => (Dialect.Features & feature) != 0;

    /// <summary>Creates a text type.</summary>
    /// <param name="length">Length.</param>
    /// <returns>The declared type.</returns>
    internal string TextOf(int length) => $"{Text}({length})";

    /// <summary>Runs steps as one script.</summary>
    /// <param name="steps">Steps.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidOperationException">The database rejected the script. The message contains it.</exception>
    internal async Task RunAsync(IReadOnlyList<DesignStep> steps)
    {
        var script = Dialect.Script(steps);
        if (script.Length == 0)
        {
            return;
        }

        try
        {
            await Run(script);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException($"{exception.Message}\n{script}", exception);
        }
    }

    /// <summary>Runs a statement that may fail.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>The error text, or null.</returns>
    internal async Task<string?> TryAsync(string sql)
    {
        try
        {
            await Run(sql);
            return null;
        }
        catch (Exception exception) when (exception is DbException or FormatException or InvalidOperationException or KeyNotFoundException)
        {
            return exception.Message;
        }
    }

    /// <summary>Reads one value.</summary>
    /// <param name="sql">Query.</param>
    /// <returns>The first value as text.</returns>
    internal async Task<string?> ValueAsync(string sql) => Convert.ToString((await Query(sql))[0][0], CultureInfo.InvariantCulture);
}
