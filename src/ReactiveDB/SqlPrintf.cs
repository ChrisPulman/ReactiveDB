// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Evaluates percent-based SQL formatting.</summary>
internal static class SqlPrintf
{
    /// <summary>Maximum padding width.</summary>
    private const int MaximumWidth = 1_000_000;

    /// <summary>Maximum precision.</summary>
    private const int MaximumPrecision = 99;

    /// <summary>Default floating precision.</summary>
    private const int DefaultPrecision = 6;

    /// <summary>Bounded conversion pattern.</summary>
    private static readonly Regex Conversion = new(@"^([1-9][0-9]{0,6}\$)?(-)?([0-9]{0,7})(\.[0-9]{1,3})?([sdxXfeE])", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Binds percent formatting arguments.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound formatter.</returns>
    /// <exception cref="FormatException">No template was supplied.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count == 0)
        {
            throw new FormatException("PRINTF requires a template.");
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

            return Translate(Convert.ToString(values[0], CultureInfo.InvariantCulture)!, values);
        };
    }

    /// <summary>Translates conversion fields to indexed replacement fields.</summary>
    /// <param name="template">Percent template.</param>
    /// <param name="values">Template and values.</param>
    /// <returns>Replacement template.</returns>
    /// <exception cref="FormatException">A conversion or argument index is invalid.</exception>
    private static string Translate(string template, object?[] values)
    {
        var output = new StringBuilder();
        var token = SqlQueryScope.Active?.Token ?? CancellationToken.None;
        var automatic = 0;
        for (var index = 0; index < template.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var current = template[index];
            if (current != '%')
            {
                _ = output.Append(current);
                continue;
            }

            if (index + 1 < template.Length && template[index + 1] == '%')
            {
                _ = output.Append('%');
                index++;
                continue;
            }

            var match = Conversion.Match(template[(index + 1)..]);
            if (!match.Success)
            {
                throw new FormatException("Invalid PRINTF conversion.");
            }

            var position = match.Groups[1].Success
                ? int.Parse(match.Groups[1].Value.AsSpan(0, match.Groups[1].Length - 1), CultureInfo.InvariantCulture) - 1
                : automatic;
            automatic++;
            if (position >= values.Length - 1)
            {
                throw new FormatException("PRINTF argument index is out of range.");
            }

            _ = output.Append(Render(values[position + 1]!, match));
            index += match.Length;
        }

        return output.ToString();
    }

    /// <summary>Renders a bounded conversion.</summary>
    /// <param name="value">Argument.</param>
    /// <param name="match">Parsed field.</param>
    /// <returns>Rendered text.</returns>
    /// <exception cref="FormatException">Width or precision exceeds its limit.</exception>
    private static string Render(object value, Match match)
    {
        var width = match.Groups[3].Length == 0 ? 0 : int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        var precision = match.Groups[4].Success ? int.Parse(match.Groups[4].Value.AsSpan(1), CultureInfo.InvariantCulture) : -1;
        if (width > MaximumWidth || precision > MaximumPrecision)
        {
            throw new FormatException("PRINTF width or precision exceeds its limit.");
        }

        var type = match.Groups[5].Value[0];
        var text = type == 's' ? StringText(value, precision) : NumericText(value, type, precision);
        return Pad(text, width, precision, type, match);
    }

    /// <summary>Formats a string argument.</summary>
    /// <param name="value">Argument.</param>
    /// <param name="precision">Maximum length.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Argument is not text.</exception>
    private static string StringText(object value, int precision)
    {
        if (value is not string stringValue)
        {
            throw new FormatException("PRINTF string conversion requires text.");
        }

        return precision < 0 ? stringValue : stringValue[..Math.Min(precision, stringValue.Length)];
    }

    /// <summary>Formats a numeric argument.</summary>
    /// <param name="value">Argument.</param>
    /// <param name="type">Conversion.</param>
    /// <param name="precision">Precision.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Argument is not numeric.</exception>
    private static string NumericText(object value, char type, int precision)
    {
        if (value is not IFormattable number)
        {
            throw new FormatException("PRINTF numeric conversion requires a number.");
        }

        var format = type is 'd' or 'x' or 'X'
            ? $"{type}{Math.Max(precision, 0).ToString(CultureInfo.InvariantCulture)}"
            : $"{type}{(precision < 0 ? DefaultPrecision : precision).ToString(CultureInfo.InvariantCulture)}";
        return number.ToString(format, CultureInfo.InvariantCulture)
            .Replace("e+0", "e+", StringComparison.Ordinal)
            .Replace("e-0", "e-", StringComparison.Ordinal)
            .Replace("E+0", "E+", StringComparison.Ordinal)
            .Replace("E-0", "E-", StringComparison.Ordinal);
    }

    /// <summary>Pads a converted field.</summary>
    /// <param name="text">Text.</param>
    /// <param name="width">Width.</param>
    /// <param name="precision">Precision.</param>
    /// <param name="type">Conversion.</param>
    /// <param name="match">Parsed field.</param>
    /// <returns>Padded text.</returns>
    private static string Pad(string text, int width, int precision, char type, Match match)
    {
        if (match.Groups[2].Success)
        {
            return text.PadRight(width);
        }

        var zero = type != 's' && (precision < 0 || type is 'f' or 'e' or 'E') && match.Groups[3].Value.StartsWith('0');
        if (zero && text.StartsWith('-'))
        {
            return $"-{text[1..].PadLeft(Math.Max(width - 1, 0), '0')}";
        }

        return text.PadLeft(width, zero ? '0' : ' ');
    }
}
