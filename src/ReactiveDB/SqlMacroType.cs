// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Validates macro parameter types before inserting them into SQL.</summary>
internal static class SqlMacroType
{
    /// <summary>Maximum number of decimal type parameters.</summary>
    private const int DecimalParameterCount = 2;

    /// <summary>Validates a complete scalar cast target without converting a value.</summary>
    /// <param name="declaration">The parameter type declaration.</param>
    /// <returns>A whitespace-normalized SQL type declaration.</returns>
    /// <exception cref="FormatException">The declaration is not a supported scalar cast target.</exception>
    internal static string Validate(string declaration)
    {
        var type = string.Join(" ", declaration.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        var opening = type.IndexOf('(');
        var name = (opening < 0 ? type : type[..opening]).Trim();
        if (name is "DECIMAL" or "NUMERIC")
        {
            return Decimal(type, name, opening);
        }

        _ = SqlCast.Resolve(type);
        return type;
    }

    /// <summary>Validates decimal parameters through the fixed-point cast binder.</summary>
    /// <param name="type">The complete normalized declaration.</param>
    /// <param name="name">The decimal type alias.</param>
    /// <param name="opening">The opening parenthesis position, or minus one.</param>
    /// <returns>The normalized decimal declaration.</returns>
    /// <exception cref="FormatException">The parameters are invalid.</exception>
    private static string Decimal(string type, string name, int opening)
    {
        if (opening < 0)
        {
            _ = SqlCast.FixedPoint(SqlCast.DefaultWidth, SqlCast.DefaultScale);
            return name;
        }

        if (!type.EndsWith(')'))
        {
            throw new FormatException("Invalid macro parameter type.");
        }

        var parts = type[(opening + 1)..^1].Split(',');
        if (parts.Length > DecimalParameterCount)
        {
            throw new FormatException("Invalid decimal parameters.");
        }

        var width = Parameter(parts[0]);
        var scale = parts.Length == DecimalParameterCount ? Parameter(parts[1]) : 0;
        _ = SqlCast.FixedPoint(width, scale);
        return string.Create(CultureInfo.InvariantCulture, $"{name}({width},{scale})");
    }

    /// <summary>Reads an unsigned decimal type parameter.</summary>
    /// <param name="text">The parameter text.</param>
    /// <returns>The parsed parameter.</returns>
    /// <exception cref="FormatException">The parameter is not an unsigned integer.</exception>
    private static int Parameter(string text) =>
        int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException("Invalid decimal parameter.");
}
