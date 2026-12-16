// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Converts SQL column values and enforces nullability before publication.</summary>
internal sealed class SqlColumn
{
    /// <summary>One identifier, a scalar type, and optional column constraints.</summary>
    private static readonly Regex Declaration = new(
        @"\A(?<name>\w+)\s+(?<type>\w+)(?:\s*\(\s*(?<width>\d+)(?:\s*,\s*(?<scale>\d+))?\s*\))?(?<rest>(?:\s+[\s\S]*)?)\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Consumes a single constraint without splitting inside a quoted literal.</summary>
    private static readonly Regex Constraint = new(
        @"\A\s+(?:(?<key>PRIMARY\s+KEY)|(?<required>NOT\s+NULL)|DEFAULT\s+(?<literal>'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|NULL|TRUE|FALSE))",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Bound converter for the declared type.</summary>
    private readonly Func<object, object?> _convert;

    /// <summary>Initializes a new instance of the <see cref="SqlColumn"/> class.</summary>
    /// <param name="text">Column declaration.</param>
    /// <exception cref="FormatException">Invalid column type or constraints.</exception>
    internal SqlColumn(string text)
    {
        var match = Declaration.Match(text);
        if (!match.Success)
        {
            throw new FormatException($"Invalid column declaration '{text}'.");
        }

        Name = match.Groups["name"].Value;
        TypeName = text[match.Groups["type"].Index..match.Groups["rest"].Index];
        _convert = Converter(match.Groups);
        var rest = match.Groups["rest"].Value;
        var hasDefault = false;
        while (rest.Length != 0)
        {
            var part = Constraint.Match(rest);
            if (part.Groups["key"].Success && !Primary)
            {
                Primary = true;
            }
            else if (part.Groups["required"].Success && !Required)
            {
                Required = true;
            }
            else if (part.Groups["literal"].Success && !hasDefault)
            {
                DefaultValue = ConvertValue(SqlConstants.ConvertLiteral(part.Groups["literal"].ValueSpan));
                hasDefault = true;
            }
            else
            {
                throw new FormatException($"Unsupported or repeated constraint on '{Name}'.");
            }

            rest = rest[part.Length..];
        }
    }

    /// <summary>Gets the visible name.</summary>
    internal string Name { get; }

    /// <summary>Gets the type including precision and scale without source constraints.</summary>
    internal string TypeName { get; }

    /// <summary>Gets a value indicating whether this column declares a primary key.</summary>
    internal bool Primary { get; }

    /// <summary>Gets a value indicating whether nulls are forbidden.</summary>
    internal bool Required { get; }

    /// <summary>Gets the value for an omitted insert column.</summary>
    internal object? DefaultValue { get; }

    /// <summary>Applies the declared type to a non-null input.</summary>
    /// <param name="value">Proposed value.</param>
    /// <returns>Converted value or SQL null.</returns>
    /// <exception cref="FormatException">The value cannot be represented.</exception>
    internal object? ConvertValue(object? value) =>
        value is null ? null : _convert(value) ?? throw new FormatException($"Invalid value for column '{Name}'.");

    /// <summary>Binds the same invariant conversions as CAST.</summary>
    /// <param name="groups">Parsed type and parameters.</param>
    /// <returns>Bound conversion.</returns>
    /// <exception cref="FormatException">Unsupported type parameters.</exception>
    private static Func<object, object?> Converter(GroupCollection groups)
    {
        var name = groups["type"].Value;
        var width = groups["width"];
        if (!name.Equals("DECIMAL", StringComparison.OrdinalIgnoreCase) && !name.Equals("NUMERIC", StringComparison.OrdinalIgnoreCase))
        {
            return width.Success ? throw new FormatException("Only decimal types accept precision.") : SqlCast.Resolve(name);
        }

        if (!width.Success)
        {
            return SqlCast.FixedPoint(SqlCast.DefaultWidth, SqlCast.DefaultScale);
        }

        var scale = groups["scale"];
        return SqlCast.FixedPoint(int.Parse(width.ValueSpan, CultureInfo.InvariantCulture), scale.Success ? int.Parse(scale.ValueSpan, CultureInfo.InvariantCulture) : 0);
    }
}
