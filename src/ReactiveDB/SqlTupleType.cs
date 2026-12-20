// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Converts ordered tuple fields according to their declared types.</summary>
/// <param name="fields">Declared field types in position order.</param>
internal sealed class SqlTupleType(SqlColumn[] fields)
{
    /// <summary>Validates and copies a tuple through its field converters.</summary>
    /// <param name="value">Tuple or recovered ordered values.</param>
    /// <returns>A new tuple containing the converted fields.</returns>
    /// <exception cref="FormatException">The input has an invalid shape or field value.</exception>
    internal object Convert(object value)
    {
        if (value is not IReadOnlyList<object?> source)
        {
            throw new FormatException("Tuple value must be an ordered sequence.");
        }

        if (source.Count != fields.Length)
        {
            var position = Math.Min(source.Count, fields.Length) + 1;
            throw new FormatException($"Tuple has an invalid number of fields at position {position}.");
        }

        var result = new object?[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            try
            {
                result[i] = fields[i].ConvertValue(source[i]);
            }
            catch (FormatException error)
            {
                throw new FormatException($"Invalid tuple field at position {i + 1}.", error);
            }
        }

        return new SqlTuple(result);
    }
}
