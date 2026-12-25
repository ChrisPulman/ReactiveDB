// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB.UI.Data.Native;

/// <summary>The fields found in the rows of one application table.</summary>
internal sealed class ApplicationShape
{
    /// <summary>Column name of rows that are single values.</summary>
    private const string ValueColumn = "value";

    /// <summary>Rows shown when the user chooses a key.</summary>
    private const int SampleRows = 3;

    /// <summary>Name endings of fields that identify rows, best first.</summary>
    private static readonly string[] KeyEndings = ["id", "key", "guid", "code", "number"];

    /// <summary>Fields by name, in the order of their first appearance.</summary>
    private readonly OrderedDictionary<string, ApplicationField> _fields = new(StringComparer.Ordinal);

    /// <summary>First rows as JSON text.</summary>
    private readonly List<string> _sample = [];

    /// <summary>Field for rows that are not objects.</summary>
    private readonly ApplicationField _value = new(null);

    /// <summary>Whether a row is not an object.</summary>
    private bool _hasValues;

    /// <summary>Initializes a new instance of the <see cref="ApplicationShape"/> class.</summary>
    /// <param name="name">Table name.</param>
    private ApplicationShape(string name) => Name = name;

    /// <summary>Gets the table name.</summary>
    internal string Name { get; }

    /// <summary>Gets a value indicating whether the user must say which field identifies a row.</summary>
    internal bool NeedsKey => !_hasValues && _fields.Count != 0;

    /// <summary>Reads every row, because one row can change the type of a column.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="snapshot">Database opened with whole rows as keys.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The fields.</returns>
    internal static async Task<ApplicationShape> ReadAsync(string name, DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        var shape = new ApplicationShape(name);
        await foreach (var row in snapshot.Open(Whole(name)).ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            shape.Include(row);
        }

        return shape;
    }

    /// <summary>Creates a definition that treats every distinct row as its own key.</summary>
    /// <param name="name">Table name.</param>
    /// <returns>The definition.</returns>
    internal static TableDefinition<string, JsonElement> Whole(string name) => new(name, static row => row.GetRawText());

    /// <summary>Describes the table for the question about its key.</summary>
    /// <param name="problem">Reason why an earlier answer could not be used, or null.</param>
    /// <returns>The description.</returns>
    internal UnknownTable Describe(string? problem) => new(Name, [.. _fields.Keys], Suggest(), _sample, problem);

    /// <summary>Creates the definition used to read the table.</summary>
    /// <param name="key">Field that identifies a row, or null to keep every distinct row.</param>
    /// <returns>The definition with one column for each field.</returns>
    /// <exception cref="ArgumentException">The table has no such field.</exception>
    internal TableDefinition<string, JsonElement> Define(string? key)
    {
        if (!NeedsKey)
        {
            return Whole(Name).WithColumn(ValueColumn, _value.Read);
        }

        var identity = key is null ? null : _fields.GetValueOrDefault(key) ?? throw new ArgumentException($"'{Name}' has no field '{key}'.", nameof(key));
        var definition = identity is null ? Whole(Name) : new(Name, identity.Key);
        var names = SqlName.SimpleAll([.. _fields.Keys]);
        for (var index = 0; index < names.Length; index++)
        {
            var field = _fields.GetAt(index).Value;
            definition = ReferenceEquals(field, identity) ? definition.WithKeyColumn(names[index], field.Read) : definition.WithColumn(names[index], field.Read);
        }

        return definition;
    }

    /// <summary>Finds a field whose name suggests that it identifies a row.</summary>
    /// <returns>The field, or null.</returns>
    internal string? Suggest()
    {
        foreach (var ending in KeyEndings)
        {
            string? related = null;
            foreach (var name in _fields.Keys)
            {
                if (name.Equals(ending, StringComparison.OrdinalIgnoreCase))
                {
                    return name;
                }

                related ??= IsRelated(name, ending) ? name : null;
            }

            if (related is not null)
            {
                return related;
            }
        }

        return null;
    }

    /// <summary>Recognizes names such as OrderId in the table orders.</summary>
    /// <param name="field">Field name.</param>
    /// <param name="ending">Ending of a key.</param>
    /// <returns>Whether the field is named after the table.</returns>
    private bool IsRelated(string field, string ending)
    {
        var length = field.Length - ending.Length;
        return length > 0
            && field.EndsWith(ending, StringComparison.OrdinalIgnoreCase)
            && (char.IsUpper(field[length]) || field[length - 1] is '_')
            && Name.AsSpan().StartsWith(field.AsSpan(0, length).TrimEnd('_'), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Adds the fields of one row.</summary>
    /// <param name="row">Stored row.</param>
    private void Include(JsonElement row)
    {
        if (_sample.Count < SampleRows)
        {
            _sample.Add(row.GetRawText());
        }

        _value.Include(row);
        if (row.ValueKind is not JsonValueKind.Object)
        {
            _hasValues = true;
            return;
        }

        foreach (var property in row.EnumerateObject())
        {
            if (!_fields.TryGetValue(property.Name, out var field))
            {
                field = new(property.Name);
                _fields.Add(property.Name, field);
            }

            field.Include(row);
        }
    }
}
