// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares column positions across all rows of a scalar projection.</summary>
/// <typeparam name="T">Source row type.</typeparam>
internal readonly record struct SqlRowProjector<T>
{
    /// <summary>Output names and selectors bound once per statement.</summary>
    private readonly Func<T, object?>[] _fields;

    /// <summary>Shared result column positions.</summary>
    private readonly Dictionary<string, int> _ordinals;

    /// <summary>Initializes a new instance of the <see cref="SqlRowProjector{T}"/> struct.</summary>
    /// <param name="names">Output labels.</param>
    /// <param name="aliases">Bound selectors.</param>
    /// <exception cref="FormatException">Two expressions have the same label.</exception>
    internal SqlRowProjector(string[] names, Dictionary<string, Func<T, object?>> aliases)
    {
        _fields = new Func<T, object?>[names.Length];
        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < names.Length; index++)
        {
            var name = names[index];
            if (!ordinals.TryAdd(name, index))
            {
                throw new FormatException("Duplicate projection column.");
            }

            _fields[index] = aliases[name];
        }

        _ordinals = ordinals;
    }

    /// <summary>Evaluates each expression once in output order.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Projected fields.</returns>
    internal SqlOutputRow Project(T row)
    {
        var values = new object?[_fields.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = _fields[index](row);
        }

        return new(_ordinals, values);
    }
}
