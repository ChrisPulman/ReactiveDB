// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Resolves explicit SQL conversions before row enumeration.</summary>
internal static class SqlCast
{
    /// <summary>Default precision for a decimal without parameters.</summary>
    internal const int DefaultWidth = 18;

    /// <summary>Default fractional digits for a decimal without parameters.</summary>
    internal const int DefaultScale = 3;

    /// <summary>Largest supported SQL fixed-point precision.</summary>
    internal const int MaximumWidth = SqlExactDecimal.MaximumPrecision;

    /// <summary>Static conversion delegates and SQL aliases.</summary>
    private static readonly FrozenDictionary<string, (SqlTypeInfo Type, Func<object, object?> Convert)> Conversions = CreateConversions();

    /// <summary>Binds a type name to an invariant conversion.</summary>
    /// <param name="name">Target type name.</param>
    /// <returns>Conversion returning null on failure.</returns>
    /// <exception cref="FormatException">Unsupported SQL type.</exception>
    internal static Func<object, object?> Resolve(string name) =>
        Conversions.TryGetValue(Normalize(name), out var convert)
            ? convert.Convert
            : SqlNamedType.Find(name)?.Convert ?? SqlExtensionTypes.Resolve(name) ?? throw new FormatException($"Unsupported cast target '{SqlQuotedNames.Decode(name)}'.");

    /// <summary>Looks up a scalar alias without requiring unsupported or nested types to have a scalar converter.</summary>
    /// <param name="alias">Source declaration.</param>
    /// <returns>Canonical scalar name if known.</returns>
    internal static string? ScalarName(string alias) => Conversions.TryGetValue(alias, out var converter) ? converter.Type.Name : null;

    /// <summary>Normalizes scalar aliases and keeps parameterized declarations when binding numeric functions.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="operand">Bound expression.</param>
    /// <returns>Canonical declaration or null for an untyped expression.</returns>
    internal static string? ScalarDeclaration<T>(Func<T, object?> operand)
    {
        var name = SqlTypeInspection.Declaration(operand);
        return name is null ? null : ScalarName(name) ?? name;
    }

    /// <summary>Gets the canonical type name shared by aliases.</summary>
    /// <param name="alias">Non-decimal type identifier.</param>
    /// <returns>Canonical SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlTypeInfo Canonical(string alias) => SqlExtensionTypes.Describe(alias) ?? Conversions[Normalize(alias)].Type;

    /// <summary>Rounds before checking the available integer digits.</summary>
    /// <param name="width">Total decimal digits.</param>
    /// <param name="scale">Fractional digits.</param>
    /// <returns>Fixed point converter.</returns>
    /// <exception cref="FormatException">Unsupported width or scale.</exception>
    internal static Func<object, object?> FixedPoint(int width, int scale)
    {
        if (width is < 1 or > MaximumWidth || scale < 0 || scale > width)
        {
            throw new FormatException("Decimal precision must be 1 through 38 and scale cannot exceed precision.");
        }

        return value => SqlExactDecimal.Cast(value, width, scale);
    }

    /// <summary>Normalizes whitespace in multiword SQL type aliases.</summary>
    /// <param name="name">Type declaration.</param>
    /// <returns>Normalized alias.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Normalize(string name) => string.Join(" ", name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Registers all aliases against statically referenced conversion routines.</summary>
    /// <returns>Case-insensitive lookup.</returns>
    private static FrozenDictionary<string, (SqlTypeInfo Type, Func<object, object?> Convert)> CreateConversions()
    {
        const int binary = 2;
        const int wideBytes = 16;
        const int singlePrecision = 24;
        const int doublePrecision = 53;
        const int fractionalSeconds = 6;
        var types = new Dictionary<string, (SqlTypeInfo Type, Func<object, object?> Convert)>(StringComparer.OrdinalIgnoreCase);
        Register(Integer<sbyte>, SqlTypeInfo.Integer("TINYINT", sizeof(byte)), "INT1");
        Register(Integer<short>, SqlTypeInfo.Integer("SMALLINT", sizeof(short)), "INT2", "INT16", "SHORT");
        Register(Integer<int>, SqlTypeInfo.Integer("INTEGER", sizeof(int)), "INT", "INT4", "INT32", "SIGNED");
        Register(Integer<long>, SqlTypeInfo.Integer("BIGINT", sizeof(long)), "INT8", "INT64", "LONG");
        Register(Integer<Int128>, SqlTypeInfo.Integer("HUGEINT", wideBytes), "INT128");
        Register(Integer<UInt128>, SqlTypeInfo.Integer("UHUGEINT", wideBytes), "UINT128");
        Register(SqlBigNumber.Cast, new("BIGNUM", Radix: binary, Scale: 0));
        Register(Integer<byte>, SqlTypeInfo.Integer("UTINYINT", sizeof(byte)), "UINT8");
        Register(Integer<ushort>, SqlTypeInfo.Integer("USMALLINT", sizeof(short)), "UINT16");
        Register(Integer<uint>, SqlTypeInfo.Integer("UINTEGER", sizeof(int)), "UINT32");
        Register(Integer<ulong>, SqlTypeInfo.Integer("UBIGINT", sizeof(long)), "UINT64");
        Register(Floating<float>, new("REAL", singlePrecision, binary), "FLOAT", "FLOAT4");
        Register(Floating<double>, new("DOUBLE", doublePrecision, binary), "FLOAT8");
        Register(Truth, new("BOOLEAN"), "BOOL", "LOGICAL");
        Register(Format, new("VARCHAR"), "TEXT", "STRING", "CHAR", "BPCHAR");
        Register(LogicalType, new("TYPE"));
        Register(SqlJsonCast.Convert, new("JSON"));
        Register(SqlInterval.Convert, new("INTERVAL"));
        Register(SqlTemporal.Date, new("DATE", TimePrecision: 0));
        Register(SqlTimeWithOffset.Convert, new("TIME WITH TIME ZONE", TimePrecision: 6), "TIMETZ");
        Register(SqlTemporal.Time, new("TIME", TimePrecision: fractionalSeconds));
        Register(SqlTemporal.Timestamp, new("TIMESTAMP", TimePrecision: fractionalSeconds), "DATETIME");
        Register(static value => SqlTemporalParse.Convert(value, SqlTemporalUnit.Second), new("TIMESTAMP_S", TimePrecision: 0));
        Register(static value => SqlTemporalParse.Convert(value, SqlTemporalUnit.Millisecond), new("TIMESTAMP_MS", TimePrecision: 3));
        Register(static value => SqlTemporalParse.Convert(value, SqlTemporalUnit.Nanosecond), new("TIMESTAMP_NS", TimePrecision: 9));
        Register(SqlDateZone.Convert, new("TIMESTAMP WITH TIME ZONE", TimePrecision: fractionalSeconds), "TIMESTAMPTZ");
        Register(Identifier, new("UUID"));
        Register(SqlExtensionStorage.Geometry.Convert, new(SqlExtensionStorage.Geometry.Name));
        Register(Variant.Create, new("VARIANT"));
        Register(SqlBitConversion.Convert, new("BIT"), "BITSTRING");
        Register(SqlUuidConversion.Blob, new("BLOB"), "BINARY", "VARBINARY", "BYTEA");
        return types.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        void Register(Func<object, object?> convert, in SqlTypeInfo type, params ReadOnlySpan<string> aliases)
        {
            types.Add(type.Name!, (type, convert));
            foreach (var alias in aliases)
            {
                types.Add(alias, (type, convert));
            }
        }
    }

    /// <summary>Reads a universally unique identifier.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Identifier or null.</returns>
    private static object? Identifier(object value) => value switch
    {
        Guid => value,
        Blob blob when blob.Bytes.Length == 16 => new Guid(blob.Bytes, bigEndian: true),
        string text when Guid.TryParse(text, out var parsed) => parsed,
        _ => null,
    };

    /// <summary>Retains logical type values for materialized TYPE columns.</summary>
    /// <param name="value">The input value.</param>
    /// <returns>A descriptor, or null if the input cannot be converted.</returns>
    private static object? LogicalType(object value)
    {
        if (value is not string declaration)
        {
            return value as SqlLogicalType;
        }

        try
        {
            return SqlLogicalType.Parse(declaration);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>Checks whether an input has a numeric or Boolean representation.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Whether invariant numeric conversion is supported.</returns>
    private static bool Convertible(object value) => value is bool || SqlComparison.IsNumber(value);

    /// <summary>Reads decimal text or an ordinary CLR number without throwing for invalid text.</summary>
    /// <param name="value">Input scalar other than a wide integer, exact decimal or floating point value.</param>
    /// <param name="number">Parsed decimal value.</param>
    /// <returns>Whether the value is numeric.</returns>
    private static bool Number(object value, out decimal number)
    {
        if (value is string text)
        {
            return decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }

        if (!Convertible(value))
        {
            number = default;
            return false;
        }

        number = Convert.ToDecimal(value, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>Converts integral targets with type-specific midpoint rounding.</summary>
    /// <typeparam name="TNumber">Fixed-width integer target.</typeparam>
    /// <param name="value">Input scalar.</param>
    /// <returns>Boxed integer or null on conversion failure.</returns>
    private static object? Integer<TNumber>(object value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber> => value switch
        {
            TNumber => value,
            BitString bits => SqlBitConversion.Integer<TNumber>(bits),
            Int128 wide => Narrow<TNumber>(wide),
            UInt128 wide => NarrowUnsigned<TNumber>(wide),
            BigInteger arbitrary => NarrowBig<TNumber>(arbitrary),
            ExactDecimal exact => NarrowExact<TNumber>(exact),
            _ => RoundInteger<TNumber>(value),
        };

    /// <summary>Converts text, floating point and ordinary exact operands to integers.</summary>
    /// <typeparam name="TNumber">Fixed-width integer target.</typeparam>
    /// <param name="value">Input scalar.</param>
    /// <returns>Boxed integer or null on conversion failure.</returns>
    private static object? RoundInteger<TNumber>(object value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber>
    {
        if (value is string text && TNumber.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        if (value is double or float)
        {
            return RoundFloating<TNumber>(Convert.ToDouble(value, CultureInfo.InvariantCulture));
        }

        if (!Number(value, out var number))
        {
            return null;
        }

        var rounded = decimal.Round(number, MidpointRounding.AwayFromZero);
        return rounded < decimal.CreateSaturating(TNumber.MinValue) || rounded > decimal.CreateSaturating(TNumber.MaxValue)
            ? null
            : TNumber.CreateChecked(rounded);
    }

    /// <summary>Checks both target bounds before narrowing a signed 128-bit value.</summary>
    /// <typeparam name="TNumber">Integral target.</typeparam>
    /// <param name="value">Exact integer.</param>
    /// <returns>Converted value or null on overflow.</returns>
    private static object? Narrow<TNumber>(Int128 value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber> =>
        value < Int128.CreateChecked(TNumber.MinValue) || value > Int128.CreateSaturating(TNumber.MaxValue)
            ? null
            : TNumber.CreateChecked(value);

    /// <summary>Converts an unsigned wide integer with checked destination bounds.</summary>
    /// <typeparam name="TNumber">Integral destination.</typeparam>
    /// <param name="value">Unsigned input.</param>
    /// <returns>Converted integer or null on overflow.</returns>
    private static object? NarrowUnsigned<TNumber>(UInt128 value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber> =>
        value > UInt128.CreateChecked(TNumber.MaxValue) ? null : TNumber.CreateChecked(value);

    /// <summary>Rounds a scaled coefficient and checks the destination integer range.</summary>
    /// <typeparam name="TNumber">Integral destination type.</typeparam>
    /// <param name="value">Exact decimal input.</param>
    /// <returns>Converted integer or null on overflow.</returns>
    private static object? NarrowExact<TNumber>(ExactDecimal value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber>
    {
        var integer = SqlExactDecimal.Rescale(value.Coefficient, value.Scale, 0);
        return NarrowBig<TNumber>(integer);
    }

    /// <summary>Checks exact bounds before converting an arbitrary precision integer.</summary>
    /// <typeparam name="TNumber">Integral target.</typeparam>
    /// <param name="integer">Value after rounding.</param>
    /// <returns>The converted value or null on overflow.</returns>
    private static object? NarrowBig<TNumber>(BigInteger integer)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber> =>
        integer >= BigInteger.CreateChecked(TNumber.MinValue) && integer <= BigInteger.CreateChecked(TNumber.MaxValue)
            ? (object)TNumber.CreateChecked(integer)
            : null;

    /// <summary>Rounds floating-point inputs without losing significant integer bits to decimal conversion.</summary>
    /// <typeparam name="TNumber">Integral target.</typeparam>
    /// <param name="value">Floating-point input.</param>
    /// <returns>Nearest representable integer or null on overflow.</returns>
    private static object? RoundFloating<TNumber>(double value)
        where TNumber : struct, IBinaryInteger<TNumber>, IMinMaxValue<TNumber>
    {
        const int signedBits = 127;
        var limit = Math.ScaleB(1, signedBits);
        var rounded = Math.Round(value);
        if (typeof(TNumber) == typeof(UInt128))
        {
            return rounded >= 0 && rounded < limit + limit ? UInt128.CreateChecked(rounded) : null;
        }

        return rounded >= -limit && rounded < limit ? Narrow<TNumber>(Int128.CreateChecked(rounded)) : null;
    }

    /// <summary>Parses a floating point value with an optional exponent.</summary>
    /// <typeparam name="TNumber">Floating point target.</typeparam>
    /// <param name="value">Input scalar.</param>
    /// <returns>Converted number or null on invalid text.</returns>
    private static object? Floating<TNumber>(object value)
        where TNumber : struct, IFloatingPointIeee754<TNumber>
    {
        if (value is string text)
        {
            return TNumber.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        }

        if (value is BigInteger arbitrary)
        {
            return typeof(TNumber) == typeof(double)
                ? SqlIntegerRatio.ToDouble(arbitrary)
                : TNumber.CreateTruncating(arbitrary);
        }

        if (value is UInt128 unsigned)
        {
            return TNumber.CreateTruncating(unsigned);
        }

        if (value is Int128 wide)
        {
            return TNumber.CreateTruncating(wide);
        }

        return Convertible(value) ? TNumber.CreateTruncating(SqlWideMath.ToDouble(value)) : null;
    }

    /// <summary>Converts a Boolean or numeric input, or a recognized text spelling.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Shared Boolean result or null.</returns>
    private static object? Truth(object value) => value switch
    {
        Int128 wide => SqlComparison.Box(wide != 0),
        UInt128 wide => SqlComparison.Box(wide != 0),
        BigInteger arbitrary => SqlComparison.Box(!arbitrary.IsZero),
        ExactDecimal exact => SqlComparison.Box(exact.Coefficient != 0),
        string text => ParseTruth(text),
        _ => Convertible(value) ? SqlComparison.Box(Convert.ToBoolean(value, CultureInfo.InvariantCulture)) : null,
    };

    /// <summary>Recognizes SQL Boolean text spellings.</summary>
    /// <param name="text">Input token.</param>
    /// <returns>Boxed Boolean or null for unknown text.</returns>
    private static object? ParseTruth(string text)
    {
        var token = text.AsSpan().Trim();
        var result = token switch
        {
            "1" or "t" or "T" => true,
            "0" or "f" or "F" => false,
            _ => bool.TryParse(token, out var parsed) ? parsed : (bool?)null,
        };

        return SqlComparison.Box(result);
    }

    /// <summary>Formats Boolean values using SQL spelling.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Invariant text.</returns>
    /// <exception cref="InvalidDataException">A stored exact decimal has a nondecimal declaration.</exception>
    /// <exception cref="ExtensionCodecUnavailableException">The value needs an unavailable codec.</exception>
    private static string? Format(object value) => value switch
    {
        BitString bits => bits.ToString(),
        true => "true",
        false => "false",
        SqlExactDecimal.Stored => throw new InvalidDataException("An exact decimal cell must have a decimal declaration."),
        SqlUnavailableValue missing => throw missing.Error(),
        _ => SqlTemporal.Format(value),
    };
}
