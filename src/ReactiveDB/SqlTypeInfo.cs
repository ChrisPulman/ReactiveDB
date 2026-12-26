// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Type dimensions exposed through the SQL catalog.</summary>
/// <param name="Name">Canonical type name.</param>
/// <param name="Precision">Numeric digits.</param>
/// <param name="Radix">Numeric base.</param>
/// <param name="Scale">Fractional digits.</param>
/// <param name="TimePrecision">Fractional seconds.</param>
internal readonly record struct SqlTypeInfo(string? Name, int? Precision = null, int? Radix = null, int? Scale = null, int? TimePrecision = null)
{
    /// <summary>Reads a declared type or a directly projected view type.</summary>
    /// <param name="column">Declared table column.</param>
    /// <param name="types">View column types.</param>
    /// <param name="index">Ordinal offset.</param>
    /// <returns>Canonical type name when available.</returns>
    internal static SqlTypeInfo Field(SqlColumn? column, string?[]? types, int index) =>
        (column?.TypeName ?? types?[index]) is { } declaration ? Describe(declaration) : default;

    /// <summary>Normalizes type aliases without evaluating stored rows.</summary>
    /// <param name="declaration">Validated SQL type.</param>
    /// <returns>Catalog description.</returns>
    internal static SqlTypeInfo Describe(string declaration)
    {
        if (SqlNamedType.Find(declaration) is { } named)
        {
            return new(SqlSchemaNames.Display(named.Name));
        }

        if (declaration.StartsWith("MAP(", StringComparison.OrdinalIgnoreCase))
        {
            var open = declaration.IndexOf('(');
            var end = SqlNesting.Close(declaration, open + 1);
            var children = SqlGrammar.Split(declaration[(open + 1)..end]);
            return new($"MAP({Describe(children[0]).Name}, {Describe(children[1]).Name}){declaration[(end + 1)..]}");
        }

        var tuple = declaration.StartsWith("TUPLE", StringComparison.OrdinalIgnoreCase);
        if (tuple || declaration.StartsWith("UNION", StringComparison.OrdinalIgnoreCase) || declaration.StartsWith("STRUCT", StringComparison.OrdinalIgnoreCase))
        {
            var open = declaration.IndexOf('(');
            var end = SqlNesting.Close(declaration, open + 1);
            var fields = SqlGrammar.Split(declaration[(open + 1)..end]);
            for (var i = 0; i < fields.Length; i++)
            {
                if (tuple)
                {
                    fields[i] = Describe(fields[i]).Name!;
                    continue;
                }

                var split = fields[i].AsSpan().IndexOfAny(" \t\r\n");
                fields[i] = $"{fields[i][..split]} {Describe(fields[i][(split + 1)..].TrimStart()).Name}";
            }

            var root = declaration[..open].TrimEnd().ToUpperInvariant();
            return new($"{root}({string.Join(", ", fields)}){declaration[(end + 1)..]}");
        }

        var start = declaration.IndexOf('[');
        return start < 0 ? Scalar(declaration) : new($"{Describe(declaration[..start]).Name}{declaration[start..]}");
    }

    /// <summary>Describes an integral field.</summary>
    /// <param name="name">Canonical type.</param>
    /// <param name="bytes">Storage width.</param>
    /// <returns>Binary dimensions.</returns>
    internal static SqlTypeInfo Integer(string name, int bytes)
    {
        const int bits = 8;
        const int binary = 2;
        return new(name, bytes * bits, binary, 0);
    }

    /// <summary>Describes the scalar or list element type.</summary>
    /// <param name="declaration">Declaration without list dimensions.</param>
    /// <returns>Canonical scalar metadata.</returns>
    private static SqlTypeInfo Scalar(string declaration)
    {
        if (declaration.Equals("JSON", StringComparison.OrdinalIgnoreCase))
        {
            return new("JSON");
        }

        var open = declaration.IndexOf('(');
        if (open >= 0 && SqlColumn.SupportsCharacterLength(declaration[..open].TrimEnd()))
        {
            var length = int.Parse(declaration.AsSpan()[(open + 1)..^1], CultureInfo.InvariantCulture);
            return new(string.Create(CultureInfo.InvariantCulture, $"VARCHAR({length})"));
        }

        return declaration.StartsWith("DECIMAL", StringComparison.OrdinalIgnoreCase) || declaration.StartsWith("NUMERIC", StringComparison.OrdinalIgnoreCase)
            ? DecimalInfo(declaration)
            : SqlCast.Canonical(declaration);
    }

    /// <summary>Reads validated fixed-point dimensions.</summary>
    /// <param name="declaration">Decimal type with optional parameters.</param>
    /// <returns>Decimal precision and scale.</returns>
    private static SqlTypeInfo DecimalInfo(string declaration)
    {
        const int radix = 10;
        var width = SqlCast.DefaultWidth;
        var scale = SqlCast.DefaultScale;
        var open = declaration.IndexOf('(');
        if (open >= 0)
        {
            var args = declaration.AsSpan()[(open + 1)..^1];
            var comma = args.IndexOf(',');
            width = int.Parse(comma < 0 ? args : args[..comma], CultureInfo.InvariantCulture);
            scale = comma < 0 ? 0 : int.Parse(args[(comma + 1)..], CultureInfo.InvariantCulture);
        }

        return new(string.Create(CultureInfo.InvariantCulture, $"DECIMAL({width},{scale})"), width, radix, scale);
    }
}
