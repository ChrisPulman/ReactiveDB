// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Converts SQL column values and enforces nullability before publication.</summary>
internal sealed class SqlColumn
{
    // These fixed declaration patterns use the linear matcher. A wall-clock deadline can expire
    // while a loader is descheduled during import or checkpoint recovery.
    /// <summary>One identifier, a scalar or list type, and optional column constraints.</summary>
    private static readonly Regex Declaration = new(
        @"\A(?<name>\w+)\s+(?<type>(?i:(?:TIME|TIMESTAMP)\s+WITH\s+TIME\s+ZONE)|\w+(?:\.\w+)?)(?:\s*\(\s*(?<width>\d+)(?:\s*,\s*(?<scale>\d+))?\s*\))?(?<lists>(?:\[\s*\d*\s*\])*)(?<rest>(?:\s+[\s\S]*)?)\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Consumes a single constraint without splitting inside a quoted literal.</summary>
    private static readonly Regex Constraint = new(
        @"\A\s+(?:(?<key>PRIMARY\s+KEY)|(?<required>NOT\s+NULL)|(?<unique>UNIQUE)|DEFAULT\s+(?<literal>\[|NEXTVAL\s*\(\s*'(?<sequence>\w+)'\s*\)|"
        + SqlStringLiteral.Pattern + @"|[+-]?\d+(?:\.\d+)?|NULL|TRUE|FALSE))",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Beginning of a virtual column constraint.</summary>
    private static readonly Regex Generation = new(
        @"\A\s+GENERATED\s+ALWAYS\s+AS\s*\(",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Optional storage mode following the balanced expression.</summary>
    private static readonly Regex Storage = new(
        @"\A\s+(?:VIRTUAL|(?<stored>STORED))\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>Bound converter for the declared type.</summary>
    private Func<object, object?> _convert;

    /// <summary>Initializes a new instance of the <see cref="SqlColumn"/> class.</summary>
    /// <param name="text">Column declaration.</param>
    /// <param name="checks">Predicates bound once all column names are known.</param>
    /// <param name="references">Foreign keys bound after schema creation.</param>
    /// <exception cref="FormatException">Invalid column type or constraints.</exception>
    internal SqlColumn(string text, List<string> checks, List<SqlReference> references)
        : this(text, checks, references, 0)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlColumn"/> class. Binds a nested field.</summary>
    /// <param name="text">Declaration.</param>
    /// <param name="checks">Checks.</param>
    /// <param name="references">References.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="align">Allow missing struct fields when aligning a set operand.</param>
    /// <exception cref="FormatException">Invalid declaration or excessive composite depth.</exception>
    internal SqlColumn(string text, List<string> checks, List<SqlReference> references, int depth, bool align = false)
    {
        var original = text;
        var composite = SqlMapType.TakeComposite(ref text, depth, align);
        var match = Declaration.Match(text);
        if (!match.Success)
        {
            throw new FormatException($"Invalid column declaration '{SqlQuotedNames.Restore(text)}'.");
        }

        CheckDepth(depth, match.Groups["lists"].ValueSpan);

        Name = match.Groups["name"].Value;
        TypeName = original[match.Groups["type"].Index..(original.Length - match.Groups["rest"].Length)];
        _convert = BindConversion(composite, match.Groups, depth);
        (Coded, Guarded) = CodecNeeds(TypeName);
        var rest = match.Groups["rest"].Value;
        var hasDefault = false;
        while (rest.Length != 0)
        {
            if (SqlLayout.TakeCheck(ref rest, checks) || SqlReference.TryColumn(ref rest, Name, references))
            {
                continue;
            }

            var part = Constraint.Match(rest);
            var length = part.Length;
            if (First(part.Groups["key"], Primary))
            {
                Primary = true;
            }
            else if (First(part.Groups["required"], Required))
            {
                Required = true;
            }
            else if (First(part.Groups["unique"], Unique))
            {
                Unique = true;
            }
            else if (First(part.Groups["literal"], hasDefault))
            {
                (DefaultLiteral, DefaultValue) = ReadDefault(rest, part, ref length);
                hasDefault = true;
            }
            else
            {
                throw new FormatException($"Unsupported or repeated constraint on '{SqlQuotedNames.Decode(Name)}'.");
            }

            rest = rest[length..];
        }

        static void CheckDepth(int level, ReadOnlySpan<char> dimensions)
        {
            if (level > 0 && level + dimensions.Count('[') > SqlListType.MaximumDepth)
            {
                throw new FormatException("Composite type nesting exceeds the supported depth.");
            }
        }
    }

    /// <summary>Gets the visible name.</summary>
    internal string Name { get; }

    /// <summary>Gets the type including precision and scale without source constraints.</summary>
    internal string TypeName { get; private set; }

    /// <summary>Gets the expression evaluated for each logical row.</summary>
    internal string? GeneratedExpression { get; private init; }

    /// <summary>Gets a value indicating whether the generation expression supplies the type.</summary>
    internal bool Inferred { get; private init; }

    /// <summary>Gets a value indicating whether this column declares a primary key.</summary>
    internal bool Primary { get; }

    /// <summary>Gets a value indicating whether nulls are forbidden.</summary>
    internal bool Required { get; }

    /// <summary>Gets a value indicating whether a separate unique index is required.</summary>
    internal bool Unique { get; }

    /// <summary>Gets a value indicating whether values depend on an application codec, so they cannot be index keys.</summary>
    internal bool Coded { get; private set; }

    /// <summary>Gets a value indicating whether a stored cell can hold a value whose codec is unavailable.</summary>
    internal bool Guarded { get; private set; }

    /// <summary>Gets the original literal, including escaping, for schema changes.</summary>
    internal string? DefaultLiteral { get; }

    /// <summary>Gets the value for an omitted insert column.</summary>
    internal object? DefaultValue { get; }

    /// <summary>Gets the named field schema for a direct struct column.</summary>
    internal SqlStructType? Structure => _convert.Target as SqlStructType;

    /// <summary>Gets the bound conversion for use by named declarations.</summary>
    internal Func<object, object?> Conversion => _convert;

    /// <summary>Recognizes character types that accept a non-enforcing length annotation.</summary>
    /// <param name="name">Type name from the declaration.</param>
    /// <returns>Whether the type accepts a length.</returns>
    internal static bool SupportsCharacterLength(string name) =>
        name.Equals("CHAR", StringComparison.OrdinalIgnoreCase) || name.Equals("VARCHAR", StringComparison.OrdinalIgnoreCase);

    /// <summary>Separates a virtual expression from a top-level table declaration.</summary>
    /// <param name="text">Table field.</param>
    /// <param name="checks">Checks to bind.</param>
    /// <param name="references">References to bind.</param>
    /// <returns>Column with its expression retained for dependency binding.</returns>
    /// <exception cref="FormatException">Invalid virtual field declaration.</exception>
    internal static SqlColumn TableField(string text, List<string> checks, List<SqlReference> references)
    {
        if (!text.Contains("GENERATED", StringComparison.OrdinalIgnoreCase))
        {
            return new(text, checks, references);
        }

        var scalar = text;
        _ = SqlMapType.TakeComposite(ref scalar, 0, false);
        var parts = Declaration.Match(scalar).Groups;
        var inferred = parts["type"].Value.Equals("GENERATED", StringComparison.OrdinalIgnoreCase);
        var start = inferred ? parts["name"].Length : text.Length - parts["rest"].Length;
        var generation = Generation.Match(text[start..]);
        if (!generation.Success)
        {
            return new(text, checks, references);
        }

        var open = start + generation.Length;
        var close = SqlNesting.Close(text, open);
        var tail = text[(close + 1)..];
        var mode = Storage.Match(tail);
        if (mode.Groups["stored"].Success)
        {
            throw new FormatException("STORED generated columns are not supported.");
        }

        var declaration = text[..start] + (inferred ? " INTEGER" : string.Empty) + tail[mode.Length..];
        var column = new SqlColumn(declaration, checks, references) { GeneratedExpression = text[open..close], Inferred = inferred };
        return column.DefaultLiteral is null ? column : throw new FormatException("Generated columns cannot have a default.");
    }

    /// <summary>Completes binding once all input types are known.</summary>
    /// <param name="typeName">Expression result declaration.</param>
    internal void Infer(string typeName)
    {
        var result = new SqlColumn($"{Name} {typeName}", [], []);
        TypeName = result.TypeName;
        _convert = result._convert;
        Depend(result);
    }

    /// <summary>Inherits the codec requirements of an input to the generation expression.</summary>
    /// <param name="input">Input column.</param>
    internal void Depend(SqlColumn input)
    {
        Coded |= input.Coded;
        Guarded |= input.Guarded;
    }

    /// <summary>Records an extension type named in the generation expression.</summary>
    internal void DependOnCodec()
    {
        Coded = true;
        Guarded = true;
    }

    /// <summary>Applies the declared type to a non-null input.</summary>
    /// <param name="value">Proposed value.</param>
    /// <returns>Converted value or SQL null.</returns>
    /// <exception cref="FormatException">The value cannot be represented.</exception>
    internal object? ConvertValue(object? value) =>
        value is null ? null : _convert(value) ?? throw new FormatException($"Invalid value for column '{SqlQuotedNames.Decode(Name)}'.");

    /// <summary>Preserves scalar declarations and struct fields in a table selector.</summary>
    /// <param name="read">Cell reader.</param>
    /// <returns>Selector carrying the declared column type.</returns>
    internal Func<SqlRecord, object?> BindField(Func<SqlRecord, object?> read)
    {
        var cell = Guarded ? row => SqlUnavailableValue.Require(read(row)) : read;
        return Structure is { } type
            ? type.Bind(cell, namedType: SqlNamedType.Find(TypeName)?.Name)
            : SqlDeclaredReader<SqlRecord>.Bind(cell, TypeName);
    }

    /// <summary>Converts an equality literal only when storage equality preserves matching candidates.</summary>
    /// <param name="literal">SQL literal.</param>
    /// <returns>Storage key or null for a scan, including approximate numeric types.</returns>
    internal object? Probe(object literal)
    {
        // A scalar literal cannot serve as an equality key for a structured column.
        if (Structure is not null)
        {
            return null;
        }

        var converted = _convert(literal);
        if (converted is null or float or double)
        {
            return null;
        }

        return literal.GetType() == converted.GetType() || (SqlComparison.IsNumber(literal) && SqlComparison.IsNumber(converted)) ? converted : null;
    }

    /// <summary>Checks shared conversion semantics, including SQL aliases.</summary>
    /// <param name="other">Referenced column.</param>
    /// <returns>Whether the two columns have compatible key types.</returns>
    internal bool Compatible(SqlColumn other) => _convert == other._convert || TypeName.Equals(other.TypeName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks whether stored values use the plain scalar conversion of a type.</summary>
    /// <param name="type">Scalar type name.</param>
    /// <returns>Whether every stored value is null or the CLR type of <paramref name="type"/>.</returns>
    internal bool Stores(string type) => _convert == SqlCast.Resolve(type);

    /// <summary>Finds the codec requirements of a type, including those of the named types in it.</summary>
    /// <param name="type">Validated type declaration.</param>
    /// <returns>Whether values depend on a codec, and whether a stored cell can lack one.</returns>
    private static (bool Coded, bool Guarded) CodecNeeds(string type)
    {
        var (coded, guarded) = SqlNamedType.CodecNeeds(type);
        return (coded || SqlExtensionTypes.Declares(type), guarded || MayLackCodec(type));
    }

    /// <summary>Checks whether a type can store a versioned extension value at any depth.</summary>
    /// <param name="type">Validated type declaration.</param>
    /// <returns>Whether a cell can need a codec.</returns>
    private static bool MayLackCodec(string type) =>
        SqlExtensionTypes.Declares(type)
        || type.Contains(SqlExtensionStorage.Geometry.Name, StringComparison.OrdinalIgnoreCase)
        || type.Contains(SqlVariantTypes.Declaration, StringComparison.OrdinalIgnoreCase);

    /// <summary>Accepts each attribute at most once.</summary>
    /// <param name="group">Recognized attribute.</param>
    /// <param name="seen">Whether it already appeared.</param>
    /// <returns>Whether the attribute is new.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool First(Group group, bool seen) => group.Success && !seen;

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
            return width.Success && !ValidCharacterLength(name, width, groups["scale"])
                ? throw new FormatException("Invalid length or precision annotation.")
                : SqlCast.Resolve(name);
        }

        if (!width.Success)
        {
            return SqlCast.FixedPoint(SqlCast.DefaultWidth, SqlCast.DefaultScale);
        }

        var scale = groups["scale"];
        var digits = 0;
        if (!int.TryParse(width.ValueSpan, CultureInfo.InvariantCulture, out var precision)
            || (scale.Success && !int.TryParse(scale.ValueSpan, CultureInfo.InvariantCulture, out digits)))
        {
            throw new FormatException("Decimal precision or scale is out of range.");
        }

        return SqlCast.FixedPoint(precision, digits);
    }

    /// <summary>Binds dimensions once and selects the error format for composite targets.</summary>
    /// <param name="composite">Composite converter when present.</param>
    /// <param name="groups">Column declaration groups.</param>
    /// <param name="depth">Enclosing target depth.</param>
    /// <returns>The declared converter.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Func<object, object?> BindConversion(Func<object, object?>? composite, GroupCollection groups, int depth) =>
        SqlListType.Bind(composite ?? Converter(groups), groups["lists"].ValueSpan, false, depth > 0 || composite is not null);

    /// <summary>Validates an optional length before binding its character converter.</summary>
    /// <param name="name">Type name.</param>
    /// <param name="width">Length annotation.</param>
    /// <param name="scale">Second annotation, forbidden for character types.</param>
    /// <returns>Whether the length is valid.</returns>
    private static bool ValidCharacterLength(string name, Group width, Group scale) =>
        SupportsCharacterLength(name)
        && !scale.Success
        && int.TryParse(width.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var length)
        && length > 0;

    /// <summary>Preserves the complete default expression for later schema edits.</summary>
    /// <param name="rest">Remaining declaration.</param>
    /// <param name="part">Matched constraint prefix.</param>
    /// <param name="length">Consumed characters including nested list contents.</param>
    /// <returns>Source spelling and converted default.</returns>
    private (string Literal, object? Value) ReadDefault(string rest, Match part, ref int length)
    {
        var literal = part.Groups["literal"];
        if (literal.ValueSpan[0] == '[')
        {
            var value = SqlConstants.ReadList(rest.AsSpan(literal.Index), out var text);
            length = literal.Index + text.Length;
            return (text, ConvertDefault(value));
        }

        var sequence = part.Groups["sequence"];
        return (literal.Value, sequence.Success ? new SqlSequenceCall(sequence.Value) : ConvertDefault(SqlConstants.ConvertLiteral(literal.ValueSpan)));
    }

    /// <summary>Converts a default, or keeps it for a later attempt when its codec is not registered.</summary>
    /// <param name="value">Default literal.</param>
    /// <returns>Converted or original value.</returns>
    private object? ConvertDefault(object? value)
    {
        try
        {
            return ConvertValue(value);
        }
        catch (ExtensionCodecUnavailableException)
        {
            return value;
        }
    }
}
