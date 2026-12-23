// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Answers implicit conversion questions without evaluating operands.</summary>
internal static class SqlImplicitCast
{
    /// <summary>Double precision type name.</summary>
    private const string DoubleName = "DOUBLE";

    /// <summary>Binds a Boolean answer from two operand declarations.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Typed answer or null for unrelated functions.</returns>
    /// <exception cref="FormatException">Incorrect arity or missing type information.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "CAN_CAST_IMPLICITLY")
        {
            return null;
        }

        const int arity = 2;
        if (args.Count != arity)
        {
            throw new FormatException("CAN_CAST_IMPLICITLY requires two operands.");
        }

        var source = SqlCastReader<T>.TypeOf(args[0].Target);
        var target = SqlCastReader<T>.TypeOf(args[1].Target);
        if (source is null || target is null)
        {
            throw new FormatException("CAN_CAST_IMPLICITLY requires bound SQL types; use CAST for untyped expressions.");
        }

        var answer = Allows(source, target);
        return SqlDeclaredReader<T>.Bind(_ => answer, "BOOLEAN");
    }

    /// <summary>Checks recursive SQL declaration compatibility.</summary>
    /// <param name="source">Source declaration.</param>
    /// <param name="target">Target declaration.</param>
    /// <returns>Whether conversion is implicit.</returns>
    internal static bool Allows(string source, string target)
    {
        if (source == "NULL" || source == target)
        {
            return true;
        }

        if (target == "NULL")
        {
            return false;
        }

        return Nested(source, target);
    }

    /// <summary>Checks collection or scalar declarations.</summary>
    /// <param name="source">Source type.</param>
    /// <param name="target">Target type.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Nested(string source, string target)
    {
        var sourceList = source.EndsWith(']');
        var targetList = target.EndsWith(']');
        return sourceList || targetList
            ? sourceList && targetList && Collection(source, target)
            : Composite(source, target);
    }

    /// <summary>Checks recursive records and maps before scalar compatibility.</summary>
    /// <param name="source">Source declaration without collection suffixes.</param>
    /// <param name="target">Target declaration without collection suffixes.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Composite(string source, string target)
    {
        var sourceUnion = SqlSetStruct.IsUnion(source);
        var targetUnion = SqlSetStruct.IsUnion(target);
        if (sourceUnion || targetUnion)
        {
            return sourceUnion && targetUnion && Structure(source, target, true);
        }

        var sourceMap = SqlSetMap.IsMap(source);
        var targetMap = SqlSetMap.IsMap(target);
        return sourceMap || targetMap ? sourceMap && targetMap && Map(source, target) : RecordOrScalar(source, target);
    }

    /// <summary>Checks struct and tuple children before scalar compatibility.</summary>
    /// <param name="source">Source declaration.</param>
    /// <param name="target">Target declaration.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool RecordOrScalar(string source, string target)
    {
        var sourceStruct = SqlSetStruct.IsStruct(source);
        var targetStruct = SqlSetStruct.IsStruct(target);
        if (sourceStruct || targetStruct)
        {
            return sourceStruct && targetStruct && Structure(source, target, false);
        }

        var sourceTuple = IsTuple(source);
        var targetTuple = IsTuple(target);
        return sourceTuple || targetTuple ? sourceTuple && targetTuple && Tuple(source, target) : Scalar(source, target);
    }

    /// <summary>Recognizes a positional tuple declaration.</summary>
    /// <param name="declaration">Validated declaration.</param>
    /// <returns>Whether the declaration is a tuple.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsTuple(string declaration) => declaration.StartsWith("TUPLE", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks positional tuple children recursively.</summary>
    /// <param name="source">Source tuple declaration.</param>
    /// <param name="target">Target tuple declaration.</param>
    /// <returns>Whether every corresponding element is implicitly convertible.</returns>
    private static bool Tuple(string source, string target)
    {
        var left = SqlGrammar.Split(source[(source.IndexOf('(') + 1)..^1]);
        var right = SqlGrammar.Split(target[(target.IndexOf('(') + 1)..^1]);
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (!Allows(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks both map child declarations recursively.</summary>
    /// <param name="source">Validated source map.</param>
    /// <param name="target">Validated target map.</param>
    /// <returns>Whether both children allow implicit conversion.</returns>
    private static bool Map(string source, string target)
    {
        var left = SqlGrammar.Split(source[(source.IndexOf('(') + 1)..^1]);
        var right = SqlGrammar.Split(target[(target.IndexOf('(') + 1)..^1]);
        return Allows(left[0], right[0]) && Allows(left[1], right[1]);
    }

    /// <summary>Checks scalar SQL types.</summary>
    /// <param name="source">Source type.</param>
    /// <param name="target">Target type.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Scalar(string source, string target)
    {
        var from = SqlTypeInfo.Describe(source);
        var to = SqlTypeInfo.Describe(target);
        if (from.Name == to.Name)
        {
            return true;
        }

        return from.Radix is not null && to.Radix is not null
            ? Numeric(from, to)
            : from.Name == "DATE" && to.Name == "TIMESTAMP";
    }

    /// <summary>Checks collection dimensions and element types.</summary>
    /// <param name="source">Source collection.</param>
    /// <param name="target">Target collection.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Collection(string source, string target)
    {
        var sourceOpen = source.LastIndexOf('[');
        var targetOpen = target.LastIndexOf('[');
        var sourceSize = source.AsSpan(sourceOpen);
        var targetSize = target.AsSpan(targetOpen);
        const int listSize = 2;
        if (sourceSize.Length != listSize && targetSize.Length != listSize && !sourceSize.SequenceEqual(targetSize))
        {
            return false;
        }

        return Allows(source[..sourceOpen], target[..targetOpen]);
    }

    /// <summary>Checks named records recursively, optionally allowing extra target members.</summary>
    /// <param name="source">Source record.</param>
    /// <param name="target">Target record.</param>
    /// <param name="allowExtra">Whether the target may have additional members.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Structure(string source, string target, bool allowExtra)
    {
        var left = Fields(source);
        var right = Fields(target);
        if (!allowExtra && left.Count != right.Count)
        {
            return false;
        }

        foreach (var field in left)
        {
            if (!right.TryGetValue(field.Key, out var destination) || !Allows(field.Value, destination))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Extracts named record declarations.</summary>
    /// <param name="declaration">Validated record type.</param>
    /// <returns>Case-insensitive field types.</returns>
    private static Dictionary<string, string> Fields(string declaration)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in SqlGrammar.Split(declaration[(declaration.IndexOf('(') + 1)..^1]))
        {
            var split = part.AsSpan().IndexOfAny(" \t\r\n");
            fields.Add(part[..split], part[(split + 1)..].TrimStart());
        }

        return fields;
    }

    /// <summary>Applies numeric widening rules.</summary>
    /// <param name="source">Canonical source number.</param>
    /// <param name="target">Canonical target number.</param>
    /// <returns>Whether conversion is implicit.</returns>
    private static bool Numeric(in SqlTypeInfo source, in SqlTypeInfo target)
    {
        if (source.Name is "REAL" or DoubleName)
        {
            return source.Name == "REAL" && target.Name == DoubleName;
        }

        if (target.Name is "REAL" or DoubleName)
        {
            return true;
        }

        const int decimalRadix = 10;
        if (source.Radix == decimalRadix)
        {
            return target.Radix == decimalRadix;
        }

        if (target.Radix == decimalRadix)
        {
            return true;
        }

        return Integral(source, target);
    }

    /// <summary>Checks signed and unsigned integer widths.</summary>
    /// <param name="source">Source integer.</param>
    /// <param name="target">Target integer.</param>
    /// <returns>Whether the target contains the source domain.</returns>
    private static bool Integral(in SqlTypeInfo source, in SqlTypeInfo target)
    {
        var sourceUnsigned = source.Name![0] == 'U';
        var targetUnsigned = target.Name![0] == 'U';
        return sourceUnsigned == targetUnsigned
            ? target.Precision >= source.Precision
            : sourceUnsigned && !targetUnsigned && target.Precision > source.Precision;
    }
}
