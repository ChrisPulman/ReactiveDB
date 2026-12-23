// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts a tagged member using its declared field type.</summary>
/// <param name="fields">Declared union members.</param>
internal sealed class SqlUnionType(SqlColumn[] fields)
{
    /// <summary>Error reported when a row does not contain exactly one member.</summary>
    private const string ExpectedOneMember = "Expected one union member.";

    /// <summary>Validated member lookup preserving declared names.</summary>
    private readonly Dictionary<string, SqlColumn> _fields = Index(fields);

    /// <summary>Rebuilds a typed union from an expression or recovered cell.</summary>
    /// <param name="value">Tagged source value.</param>
    /// <returns>Converted member with its canonical declared tag.</returns>
    /// <exception cref="FormatException">Invalid source or unknown member.</exception>
    internal object Convert(object value)
    {
        string label;
        object? member;
        if (value is SqlUnion.Value union)
        {
            label = union.Label;
            member = union.Member;
        }
        else if (value is IReadOnlyDictionary<string, object?> row)
        {
            using var entries = row.GetEnumerator();
            if (!entries.MoveNext())
            {
                throw SqlConversionPath.Shape(ExpectedOneMember);
            }

            label = entries.Current.Key;
            member = entries.Current.Value;
            if (entries.MoveNext())
            {
                throw SqlConversionPath.Shape(ExpectedOneMember);
            }
        }
        else
        {
            throw SqlConversionPath.Shape("Expected a union value.");
        }

        if (!_fields.TryGetValue(label, out var field))
        {
            throw SqlConversionPath.Shape("Unknown union member.");
        }

        try
        {
            return new SqlUnion.Value(field.Name, field.ConvertValue(member)) { Members = _fields };
        }
        catch (FormatException error)
        {
            throw SqlConversionPath.Field(field.Name, error);
        }
    }

    /// <summary>Validates unique names once when binding the declaration.</summary>
    /// <param name="fields">Declared members.</param>
    /// <returns>Case insensitive field lookup.</returns>
    /// <exception cref="FormatException">Ambiguous member declaration.</exception>
    private static Dictionary<string, SqlColumn> Index(SqlColumn[] fields)
    {
        var result = new Dictionary<string, SqlColumn>(fields.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            if (!result.TryAdd(field.Name, field))
            {
                throw new FormatException("Union members require unique names.");
            }
        }

        return result;
    }
}
