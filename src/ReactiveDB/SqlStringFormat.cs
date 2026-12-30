// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Evaluates brace-based SQL string formatting.</summary>
internal static class SqlStringFormat
{
    /// <summary>Explicit positional indexing mode.</summary>
    private const int PositionalMode = 2;

    /// <summary>Default numeric precision.</summary>
    private const int DefaultPrecision = 6;

    /// <summary>Maximum supported precision.</summary>
    private const int MaximumPrecision = 99;

    /// <summary>Maximum field width.</summary>
    private const int MaximumWidth = 1_000_000;

    /// <summary>Binds a format template and its values.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Bound arguments.</param>
    /// <returns>The formatted expression.</returns>
    /// <exception cref="FormatException">A template is required.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count == 0)
        {
            throw new FormatException("FORMAT requires a template.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < args.Count; index++)
            {
                values[index] = args[index](row);
                if (values[index] is null)
                {
                    return null;
                }
            }

            return Format(Convert.ToString(values[0], CultureInfo.InvariantCulture)!, values);
        };
    }

    /// <summary>Expands escaped braces and indexed or automatic fields.</summary>
    /// <param name="template">Format text.</param>
    /// <param name="values">Template followed by values.</param>
    /// <returns>Formatted text.</returns>
    /// <exception cref="FormatException">Braces are unmatched.</exception>
    private static string Format(string template, object?[] values)
    {
        var output = new StringBuilder();
        var automatic = 0;
        var mode = 0;
        for (var position = 0; position < template.Length; position++)
        {
            var current = template[position];
            if (current is not ('{' or '}'))
            {
                _ = output.Append(current);
                continue;
            }

            if (position + 1 < template.Length && template[position + 1] == current)
            {
                _ = output.Append(current);
                position++;
                continue;
            }

            var end = FindEnd(template, position + 1);
            if (current == '}' || end >= template.Length)
            {
                throw new FormatException("Unmatched format brace.");
            }

            SqlTextPadding.Append(output, Field(template[(position + 1)..end], values, ref automatic, ref mode));
            position = end;
        }

        return output.ToString();
    }

    /// <summary>Expands a single replacement field.</summary>
    /// <param name="field">Field text.</param>
    /// <param name="values">Values.</param>
    /// <param name="automatic">Next automatic index.</param>
    /// <param name="mode">Current indexing mode.</param>
    /// <returns>Rendered value.</returns>
    /// <exception cref="FormatException">Indices are inconsistent or out of range.</exception>
    private static string Field(string field, object?[] values, ref int automatic, ref int mode)
    {
        var colon = field.IndexOf(':');
        var indexText = colon < 0 ? field : field[..colon];
        var index = SelectIndex(indexText, values.Length - 1, ref automatic, ref mode);
        var specification = colon < 0 ? string.Empty : field[(colon + 1)..];
        specification = ExpandSpecification(specification, values, ref automatic, ref mode);

        return Render(values[index + 1]!, specification);
    }

    /// <summary>Selects a replacement argument.</summary>
    /// <param name="indexText">Index text.</param>
    /// <param name="count">Argument count.</param>
    /// <param name="automatic">Automatic index.</param>
    /// <param name="mode">Index mode.</param>
    /// <returns>Argument index.</returns>
    /// <exception cref="FormatException">Invalid argument index.</exception>
    private static int SelectIndex(string indexText, int count, ref int automatic, ref int mode)
    {
        var nextMode = indexText.Length == 0 ? 1 : PositionalMode;
        if (mode != 0 && mode != nextMode)
        {
            throw new FormatException("Cannot mix automatic and positional format fields.");
        }

        mode = nextMode;
        var index = automatic;
        if (nextMode == 1)
        {
            automatic++;
        }
        else if (!int.TryParse(indexText, NumberStyles.None, CultureInfo.InvariantCulture, out index))
        {
            throw new FormatException("Invalid format argument index.");
        }

        if (index >= count)
        {
            throw new FormatException("Format argument index is out of range.");
        }

        return index;
    }

    /// <summary>Renders one value using SQL width and precision syntax.</summary>
    /// <param name="value">Value.</param>
    /// <param name="specification">Format specification.</param>
    /// <returns>Rendered field.</returns>
    /// <exception cref="FormatException">Specification is invalid.</exception>
    private static string Render(object value, string specification) =>
        specification.StartsWith('t') ? Group(value, specification) : RenderCore(value, specification);

    /// <summary>Renders width and precision.</summary>
    /// <param name="value">Value.</param>
    /// <param name="specification">Specification.</param>
    /// <returns>Rendered value.</returns>
    /// <exception cref="FormatException">Invalid specification.</exception>
    private static string RenderCore(object value, string specification)
    {
        var spec = specification.AsSpan();
        var (alignment, fill) = ReadAlignment(ref spec, value is string);
        var zero = !spec.IsEmpty && spec[0] == '0';
        var width = ReadNumber(ref spec, 0);
        var precision = -1;
        if (!spec.IsEmpty && spec[0] == '.')
        {
            spec = spec[1..];
            precision = ReadNumber(ref spec, -1);
            if (precision < 0)
            {
                throw new FormatException("Missing precision.");
            }
        }

        var type = spec.IsEmpty ? '\0' : spec[0];
        if (spec.Length > 1 || width > MaximumWidth || precision > MaximumPrecision)
        {
            throw new FormatException("Invalid format specification.");
        }

        return Pad(ValueText(value, type, precision), width, fill, alignment, zero && value is not string);
    }

    /// <summary>Finds the matching field terminator.</summary>
    /// <param name="template">Template.</param>
    /// <param name="start">Start offset.</param>
    /// <returns>Closing offset.</returns>
    private static int FindEnd(string template, int start)
    {
        var depth = 1;
        for (var end = start; end < template.Length; end++)
        {
            if (template[end] == '{')
            {
                depth++;
            }
            else if (template[end] == '}')
            {
                depth--;
            }

            if (depth == 0)
            {
                return end;
            }
        }

        return template.Length;
    }

    /// <summary>Resolves nested width and precision fields.</summary>
    /// <param name="specification">Specification.</param>
    /// <param name="values">Arguments.</param>
    /// <param name="automatic">Automatic index.</param>
    /// <param name="mode">Index mode.</param>
    /// <returns>Expanded specification.</returns>
    /// <exception cref="FormatException">Dynamic input is invalid.</exception>
    private static string ExpandSpecification(string specification, object?[] values, ref int automatic, ref int mode)
    {
        while (specification.Contains('{', StringComparison.Ordinal))
        {
            var start = specification.IndexOf('{');
            var end = specification.IndexOf('}', start);
            var index = SelectIndex(specification[(start + 1)..end], values.Length - 1, ref automatic, ref mode);
            var value = values[index + 1]!;
            var type = Type.GetTypeCode(value.GetType());
            if (type is < TypeCode.SByte or > TypeCode.UInt64)
            {
                throw new FormatException("Dynamic dimensions require integral arguments.");
            }

            var dynamicText = Convert.ToString(value, CultureInfo.InvariantCulture)!;
            if (!int.TryParse(dynamicText, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                throw new FormatException("Dynamic width and precision require nonnegative integers.");
            }

            specification = specification[..start] + dynamicText + specification[(end + 1)..];
        }

        return specification;
    }

    /// <summary>Groups integral digits with the selected separator.</summary>
    /// <param name="value">Integral value.</param>
    /// <param name="specification">Grouping specification.</param>
    /// <returns>Grouped digits.</returns>
    /// <exception cref="FormatException">Grouping input is invalid.</exception>
    private static string Group(object value, string specification)
    {
        if (specification.Length != 2)
        {
            throw new FormatException("Grouping requires one separator.");
        }

        if (value is not (sbyte or byte or short or ushort or int or uint or long or ulong))
        {
            throw new FormatException("Grouping requires an integer.");
        }

        return ((IFormattable)value).ToString("N0", CultureInfo.InvariantCulture).Replace(',', specification[1]);
    }

    /// <summary>Reads optional fill and alignment.</summary>
    /// <param name="spec">Remaining specification.</param>
    /// <param name="text">Whether the argument is text.</param>
    /// <returns>Alignment and fill characters.</returns>
    private static (char Alignment, char Fill) ReadAlignment(ref ReadOnlySpan<char> spec, bool text)
    {
        var alignment = text ? '<' : '>';
        var fill = ' ';
        if (spec.Length >= PositionalMode && spec[1] is '<' or '>' or '^')
        {
            fill = spec[0];
            alignment = spec[1];
            spec = spec[PositionalMode..];
        }
        else if (!spec.IsEmpty && spec[0] is '<' or '>' or '^')
        {
            alignment = spec[0];
            spec = spec[1..];
        }

        return (alignment, fill);
    }

    /// <summary>Reads a decimal width or precision.</summary>
    /// <param name="spec">Remaining specification.</param>
    /// <param name="fallback">Value when no digits occur.</param>
    /// <returns>Number.</returns>
    /// <exception cref="FormatException">The number is too large.</exception>
    private static int ReadNumber(ref ReadOnlySpan<char> spec, int fallback)
    {
        var digits = 0;
        while (digits < spec.Length && char.IsAsciiDigit(spec[digits]))
        {
            digits++;
        }

        var result = fallback;
        if (digits > 0 && !int.TryParse(spec[..digits], NumberStyles.None, CultureInfo.InvariantCulture, out result))
        {
            throw new FormatException("Invalid format specification.");
        }

        spec = spec[digits..];
        return result;
    }

    /// <summary>Converts a value with the requested type and precision.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Type specifier.</param>
    /// <param name="precision">Precision.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Type is unsupported.</exception>
    private static string ValueText(object value, char type, int precision)
    {
        string text;
        if (type is '\0' or 's')
        {
            text = value is bool boolean ? boolean.ToString().ToLowerInvariant() : Convert.ToString(value, CultureInfo.InvariantCulture)!;
            if (precision >= 0)
            {
                text = text[..Math.Min(precision, text.Length)];
            }
        }
        else
        {
            text = NumericText(value, type, precision);
        }

        return text;
    }

    /// <summary>Formats a numeric value.</summary>
    /// <param name="value">Value.</param>
    /// <param name="type">Numeric type.</param>
    /// <param name="precision">Precision.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Type is unsupported.</exception>
    private static string NumericText(object value, char type, int precision)
    {
        if (value is not IFormattable number)
        {
            throw new FormatException("A numeric format requires a numeric argument.");
        }

        var digits = precision < 0 ? DefaultPrecision : precision;
        var format = type switch
        {
            'd' => "D",
            'x' => "x",
            'X' => "X",
            'f' => $"F{digits.ToString(CultureInfo.InvariantCulture)}",
            'e' => $"e{digits.ToString(CultureInfo.InvariantCulture)}",
            'E' => $"E{digits.ToString(CultureInfo.InvariantCulture)}",
            _ => throw new FormatException("Unsupported format type."),
        };
        return number.ToString(format, CultureInfo.InvariantCulture)
            .Replace("e+0", "e+", StringComparison.Ordinal)
            .Replace("e-0", "e-", StringComparison.Ordinal)
            .Replace("E+0", "E+", StringComparison.Ordinal)
            .Replace("E-0", "E-", StringComparison.Ordinal);
    }

    /// <summary>Pads a formatted field.</summary>
    /// <param name="text">Text.</param>
    /// <param name="width">Field width.</param>
    /// <param name="fill">Padding character.</param>
    /// <param name="alignment">Alignment.</param>
    /// <param name="zero">Whether numeric zero padding applies.</param>
    /// <returns>Padded text.</returns>
    private static string Pad(string text, int width, char fill, char alignment, bool zero)
    {
        width = Math.Max(width, text.Length);
        var padding = width - text.Length;
        if (zero)
        {
            return text.StartsWith('-') ? $"-{text[1..].PadLeft(width - 1, '0')}" : text.PadLeft(width, '0');
        }

        return alignment switch
        {
            '<' => text + new string(fill, padding),
            '^' => new string(fill, padding / PositionalMode) + text + new string(fill, padding - (padding / PositionalMode)),
            _ => new string(fill, padding) + text,
        };
    }
}
