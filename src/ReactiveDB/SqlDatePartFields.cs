// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains ordered field metadata for multi-part temporal extraction.</summary>
internal static class SqlDatePartFields
{
    /// <summary>Binds each requested field using the ordinary scalar evaluator.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="names">Constant field names.</param>
    /// <param name="input">Temporal input.</param>
    /// <returns>Record selector carrying its field metadata.</returns>
    /// <exception cref="FormatException">Invalid or duplicate field names.</exception>
    internal static Func<T, object?> Bind<T>(List<string> names, Func<T, object?> input)
    {
        const int maximumFields = 256;
        if (names.Count == 0 || names.Count > maximumFields || new HashSet<string>(names, StringComparer.OrdinalIgnoreCase).Count != names.Count)
        {
            throw new FormatException("Expected a nonempty list of unique date part names.");
        }

        var type = SqlStaticType.Of(input);
        var readers = new List<Func<T, object?>>(names.Count);
        foreach (var name in names)
        {
            if (!SqlDateParts.IsField(name))
            {
                throw new FormatException("Unsupported date part field.");
            }

            readers.Add(SqlProjectionReader<T>.Bind(row => Read(name, input(row)), SqlFunctionType.Part(name, type)));
        }

        return new SqlStructReader<T>(names, readers, row =>
        {
            var source = input(row);
            var result = new Dictionary<string, object?>(names.Count, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < names.Count; index++)
            {
                result.Add(names[index], Read(names[index], source));
            }

            return new SqlStructValue(result);
        }).Read;
    }

    /// <summary>Preserves SQL nulls while using the shared evaluator.</summary>
    /// <param name="name">Field unit.</param>
    /// <param name="value">Temporal operand.</param>
    /// <returns>Extracted field or null.</returns>
    private static object? Read(string name, object? value) => value is null ? null : SqlDateParts.Evaluate(name, value, false);
}
