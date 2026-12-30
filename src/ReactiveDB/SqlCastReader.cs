// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains the target declaration when a projection directly returns a cast.</summary>
/// <typeparam name="T">Input row type.</typeparam>
/// <param name="input">Source expression.</param>
/// <param name="convert">Bound conversion.</param>
/// <param name="declaration">Validated target type.</param>
/// <param name="tolerant">Return null on conversion failure.</param>
internal sealed class SqlCastReader<T>(Func<T, object?> input, Func<object, object?> convert, string declaration, bool tolerant)
{
    /// <summary>SQL text declaration.</summary>
    private const string TextType = "VARCHAR";

    /// <summary>SQL variant declaration.</summary>
    private const string VariantType = "VARIANT";

    /// <summary>Skips an intermediate wrapper when a cast consumes a variant child.</summary>
    private readonly Func<T, object?> _input = input.Target is SqlVariantExtraction<T> extraction && declaration is not (VariantType or TextType)
        ? extraction.ReadValue
        : input;

    /// <summary>JSON carries a logical document type even though its CLR payload is text.</summary>
    private readonly Func<object, object?> _convert = declaration == VariantType && TypeOf(input.Target) == "JSON"
        ? static value => SqlVariantJson.Parse((string)value)
        : convert;

    /// <summary>Gets the declared type of the projection.</summary>
    internal string Declaration { get; } = declaration;

    /// <summary>Finds outermost casts without evaluating any input rows.</summary>
    /// <param name="names">Ordered projection labels.</param>
    /// <param name="mapping">Final bindings by label.</param>
    /// <param name="structs">Struct selectors for derived table projections.</param>
    /// <returns>Positional target declarations or null when none are present.</returns>
    internal static string?[]? Declarations(string[] names, Dictionary<string, Func<T, object?>> mapping, out ISqlStruct?[]? structs)
    {
        structs = null;
        string?[]? types = null;
        for (var i = 0; i < names.Length; i++)
        {
            var reader = mapping[names[i]];
            var target = reader.Target;
            if (target is ISqlStruct fields)
            {
                structs ??= new ISqlStruct?[names.Length];
                structs[i] = fields;
            }

            var type = SqlProjectionReader<T>.ResultType(target) ?? TypeOf(target) ?? SqlStaticType.Of(reader);
            if (type is null)
            {
                continue;
            }

            types ??= new string?[names.Length];
            types[i] = type;
        }

        return types;
    }

    /// <summary>Finds the type carried by a bound expression.</summary>
    /// <param name="target">Reader target.</param>
    /// <returns>Known declaration, or null for an untyped expression.</returns>
    internal static string? TypeOf(object? target) => target switch
    {
        SqlStructReader<T>.ChoiceField field => field.Declaration,
        SqlStructReader<T> record => record.Declaration(),
        SqlLiteralReader<T> literal => literal.Declaration(),
        SqlDeclaredReader<T> declared => declared.Declaration,
        SqlCollatedReader<T> { RequiresText: true } => TextType,
        SqlVariantExtraction<T> => VariantType,
        SqlCastReader<T> reader => reader.Declaration,
        _ => null,
    };

    /// <summary>Converts a non-null input.</summary>
    /// <param name="row">Source row.</param>
    /// <returns>Converted value or null.</returns>
    /// <exception cref="FormatException">A strict conversion failed.</exception>
    internal object? Read(T row)
    {
        if (_input(row) is not { } value)
        {
            return null;
        }

        if (value is Variant variant && !Declaration.Equals(VariantType, StringComparison.OrdinalIgnoreCase))
        {
            if (variant.Value is null)
            {
                return null;
            }

            value = variant.Value;
            if (Declaration == TextType && value is IReadOnlyDictionary<string, object?> or IReadOnlyList<object?>)
            {
                return SqlVariantText.Render(value);
            }
        }

        object? result;
        try
        {
            result = _convert(value);
        }
        catch (FormatException) when (tolerant)
        {
            return null;
        }
        catch (OverflowException) when (tolerant)
        {
            return null;
        }

        return result is null && !tolerant ? throw new FormatException($"Cannot convert value to {Declaration}.") : result;
    }
}
