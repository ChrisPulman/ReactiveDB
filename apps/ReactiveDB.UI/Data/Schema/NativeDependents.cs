// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds what refers to an entry of a ReactiveDB snapshot.</summary>
/// <param name="query">Queries one snapshot.</param>
/// <param name="scope">Table, view, sequence or column.</param>
/// <param name="cancellationToken">Stops the search.</param>
internal sealed class NativeDependents(CatalogQuery query, CatalogScope scope, CancellationToken cancellationToken)
{
    /// <summary>Column holding the name of the dependent entry.</summary>
    private const string ObjectField = "object_name";

    /// <summary>Results so far.</summary>
    private readonly List<DependentModel> _found = [];

    /// <summary>Runs the search.</summary>
    /// <returns>Dependent entries.</returns>
    internal async ValueTask<List<DependentModel>> FindAsync()
    {
        var name = scope.Name ?? string.Empty;
        var sql = $"""
            SELECT schema_name, object_name, dependency_type FROM reactivedb_dependencies() WHERE referenced_object_name = {SqlName.Literal(name)}
              AND referenced_schema_name = {SqlName.Literal(scope.Schema ?? NativeReader.MainSchema)} ORDER BY dependency_type, schema_name, object_name
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var schema = CatalogRow.Text(row, DraftRows.SchemaField);
            var dependent = CatalogRow.Required(row, ObjectField);
            if (schema == scope.Schema && dependent == name)
            {
                continue;
            }

            if (CatalogRow.Text(row, "dependency_type") is "VIEW")
            {
                await AddViewAsync(schema, dependent).ConfigureAwait(false);
            }
            else
            {
                await AddReferencesAsync(schema, dependent).ConfigureAwait(false);
            }
        }

        if (scope.Column is null)
        {
            await AddDefaultsAsync(name).ConfigureAwait(false);
        }

        await AddMacrosAsync(name).ConfigureAwait(false);
        return _found;
    }

    /// <summary>Adds a view. The catalog does not list the columns that it reads, so its text decides.</summary>
    /// <param name="schema">Schema of the view.</param>
    /// <param name="name">Name of the view.</param>
    /// <returns>Completion of the check.</returns>
    private async ValueTask AddViewAsync(string? schema, string name)
    {
        if (scope.Column is { } column)
        {
            var sql = $"SELECT sql FROM reactivedb_tables() WHERE {NativeReader.Where(new(null, schema, name), DraftRows.TableField)}";
            var row = await query(sql, null, cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            var text = row is null ? null : NativeReader.Clean(CatalogRow.Text(row, NativeReader.SqlField));
            if (!SqlExpression.ReadsColumn(text, column))
            {
                return;
            }
        }

        _found.Add(new(new(CatalogKind.View, name, schema, null, scope.Database), DependencyKind.View));
    }

    /// <summary>Adds a table once for every foreign key that points to the entry.</summary>
    /// <param name="schema">Schema of the table.</param>
    /// <param name="name">Name of the table.</param>
    /// <returns>Completion of the check.</returns>
    private async ValueTask AddReferencesAsync(string? schema, string name)
    {
        var builder = new ModelBuilder(null);
        var item = new CatalogItem(CatalogKind.Table, name, schema, null, scope.Database);
        _ = builder.Add(item);
        await new NativeReader(query, CatalogScope.Of(item), builder, cancellationToken).ReadAsync(ModelParts.ForeignKeys).ConfigureAwait(false);
        foreach (var key in builder.Drafts[0].ForeignKeys)
        {
            if (key.Target.Name == scope.Name && key.Target.Schema == scope.Schema && (scope.Column is null || NameList.Contains(key.TargetColumns, scope.Column)))
            {
                _found.Add(new(item, DependencyKind.ForeignKey, string.Join(", ", key.Columns)));
            }
        }
    }

    /// <summary>Adds columns whose default takes a value from a sequence.</summary>
    /// <param name="name">Sequence name.</param>
    /// <returns>Completion of the search.</returns>
    private async ValueTask AddDefaultsAsync(string name)
    {
        var use = $"nextval({SqlName.Literal(name)})";
        const string sql = "SELECT schema_name, table_name, column_name, column_default FROM reactivedb_columns() WHERE column_default IS NOT NULL";
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var value = CatalogRow.Required(row, "column_default");
            if (!value.Equals(use, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var column = new CatalogItem(CatalogKind.Column, CatalogRow.Required(row, DraftRows.ColumnField), CatalogRow.Text(row, DraftRows.SchemaField), null, scope.Database);
            _found.Add(new(column with { Owner = CatalogRow.Text(row, DraftRows.TableField) }, DependencyKind.Default, value));
        }
    }

    /// <summary>Adds functions whose text mentions the entry.</summary>
    /// <param name="name">Table, view or sequence name.</param>
    /// <returns>Completion of the search.</returns>
    private async ValueTask AddMacrosAsync(string name)
    {
        const string sql = "SELECT schema_name, function_name, function_type, parameters, parameter_types, macro_definition FROM reactivedb_functions() WHERE internal = false";
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var text = NativeReader.Clean(CatalogRow.Text(row, "macro_definition"));
            if (SqlExpression.MentionsRelation(text, scope.Schema, name) && (scope.Column is not { } column || SqlExpression.ReadsColumn(text, column)))
            {
                _found.Add(new(MacroText.Item(row, scope.Database), DependencyKind.Routine));
            }
        }
    }
}
