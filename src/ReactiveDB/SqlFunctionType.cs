// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Declares the result type of scalar functions whose binder does not attach one.</summary>
internal static class SqlFunctionType
{
    /// <summary>Text declaration.</summary>
    private const string Text = "VARCHAR";

    /// <summary>Double precision declaration.</summary>
    private const string Real = "DOUBLE";

    /// <summary>Position of an optional capture group.</summary>
    private const int Two = 2;

    /// <summary>Field name that reads seconds as a fraction.</summary>
    private const string Epoch = "EPOCH";

    /// <summary>Result types that depend neither on the operands nor on row values.</summary>
    private static readonly Dictionary<string, string> Fixed = CreateFixed();

    /// <summary>Gets the functions with a result type independent of their operands.</summary>
    internal static IReadOnlyDictionary<string, string> Known => Fixed;

    /// <summary>Attaches a type to a bound call that has none.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <param name="reader">Bound call.</param>
    /// <returns>Typed call, or the call itself when its type is known already or depends on row values.</returns>
    internal static Func<T, object?> Attach<T>(string name, List<Func<T, object?>> args, Func<T, object?> reader) =>
        SqlStaticType.Of(reader) is null ? SqlStaticType.Attach(reader, Resolve(name, args)) : reader;

    /// <summary>Resolves a date field.</summary>
    /// <param name="unit">Field name.</param>
    /// <param name="input">Input declaration.</param>
    /// <returns>Field declaration, or null for an unknown input or field.</returns>
    internal static string? Part(string unit, string? input)
    {
        var type = SqlOperatorType.Name(input);
        if (type is null || !SqlDateParts.IsField(unit))
        {
            return null;
        }

        if (unit.Equals(Epoch, StringComparison.OrdinalIgnoreCase) || SqlEpoch.IsJulian(unit))
        {
            return Real;
        }

        return type is SqlOperatorType.Interval or "TIME WITH TIME ZONE" || SqlOffsetParts.Contains(unit) ? "BIGINT" : "INTEGER";
    }

    /// <summary>Resolves a function from its name and operands.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Declaration or null.</returns>
    private static string? Resolve<T>(string name, List<Func<T, object?>> args)
    {
        if (Fixed.TryGetValue(name, out var result))
        {
            return result;
        }

        if (args.Count == 0)
        {
            return null;
        }

        var first = SqlStaticType.Of(args[0]);
        return args.Count == 1 ? Unary(name, first) : Several(name, args, first);
    }

    /// <summary>Resolves calls with one operand.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Declaration or null.</returns>
    private static string? Unary(string name, string? type) => name switch
    {
        "CONCAT" => Joined([type]),
        _ when SqlDateParts.IsField(name) => Part(name, type),
        _ => SqlPrecision.Rounded(name, type) ?? SqlCollectionDeclaration.UnaryResult(name, type),
    };

    /// <summary>Resolves calls with at least two operands.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <param name="first">First operand declaration.</param>
    /// <returns>Declaration or null.</returns>
    private static string? Several<T>(string name, List<Func<T, object?>> args, string? first)
    {
        var second = SqlStaticType.Of(args[1]);
        return name switch
        {
            "CONCAT" => Joined(args.ConvertAll(SqlStaticType.Of)),
            "DATE_PART" or "DATEPART" => Literal(args[0]) is { } unit ? Part(unit, second) : null,
            "REGEXP_EXTRACT" => args.Count == Two || SqlIntegerMath.KnownInteger(SqlStaticType.Of(args[Two])) ? Text : null,
            "STRUCT_EXTRACT" => Literal(args[1]) is { } field ? SqlSetStruct.Field(first, field) : null,
            _ => Pair(name, first, second),
        };
    }

    /// <summary>Resolves calls from the types of two operands.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <param name="first">First operand declaration.</param>
    /// <param name="second">Second operand declaration.</param>
    /// <returns>Declaration or null.</returns>
    private static string? Pair(string name, string? first, string? second) => name switch
    {
        "DATE_TRUNC" or "DATETRUNC" or "TIME_BUCKET" => Truncated(second),
        "TIMEZONE" => Zoned(second),
        "REPEAT" => first == SqlOperatorType.Bytes ? first : Text,
        "EQUI_WIDTH_BINS" => Bins(first, second),
        _ => Operator(name) is { } symbol ? SqlOperatorType.Resolve(first, second, symbol) : SqlPrecision.Rounded(name, first),
    };

    /// <summary>Finds the operator with the same result type as a function.</summary>
    /// <param name="name">Normalized function name.</param>
    /// <returns>Operator or null.</returns>
    private static string? Operator(string name) => name switch
    {
        "DATE_ADD" or "ADD" => "+",
        "SUBTRACT" => "-",
        "MULTIPLY" => "*",
        "XOR" => name,
        _ => null,
    };

    /// <summary>Resolves truncation, which keeps the type of a temporal operand.</summary>
    /// <param name="type">Operand declaration.</param>
    /// <returns>Operand declaration, or null for another type.</returns>
    private static string? Truncated(string? type) => SqlOperatorType.IsCalendar(type) || type is SqlOperatorType.Interval or "TIME" ? type : null;

    /// <summary>Reads a constant text operand.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="reader">Operand.</param>
    /// <returns>Text, or null for another operand.</returns>
    private static string? Literal<T>(Func<T, object?> reader) => reader.Target is SqlLiteralReader<T> { Value: string text } ? text : null;

    /// <summary>Resolves the conversion between a local and an absolute timestamp.</summary>
    /// <param name="type">Input declaration.</param>
    /// <returns>Opposite timestamp declaration or null.</returns>
    private static string? Zoned(string? type) => SqlOperatorType.Name(type) switch
    {
        "TIMESTAMP" => "TIMESTAMPTZ",
        "TIMESTAMP WITH TIME ZONE" => "TIMESTAMP",
        _ => null,
    };

    /// <summary>Resolves concatenation of text or lists.</summary>
    /// <param name="types">Operand declarations.</param>
    /// <returns>Text or list declaration, or null when an operand is unknown.</returns>
    private static string? Joined(List<string?> types)
    {
        if (types.TrueForAll(static type => type is not null && !type.EndsWith(']')))
        {
            return Text;
        }

        var result = types[0];
        for (var index = 1; index < types.Count && result is not null; index++)
        {
            result = types[index] is { } type && type.EndsWith(']') ? SqlOperatorType.Resolve(result, type, "||") : null;
        }

        return result;
    }

    /// <summary>Resolves histogram boundaries.</summary>
    /// <param name="first">Lower bound declaration.</param>
    /// <param name="second">Upper bound declaration.</param>
    /// <returns>List declaration, or null for bounds of different kinds.</returns>
    private static string? Bins(string? first, string? second)
    {
        if (first is null || second is null || !SqlOperatorType.IsNumber(first) || !SqlOperatorType.IsNumber(second))
        {
            return first is null || first != second ? null : $"{first}[]";
        }

        var wide = SqlIntegerMath.KnownInteger(first) && SqlIntegerMath.KnownInteger(second) ? "BIGNUM[]" : "DOUBLE[]";
        return SqlMath.IntegralType(first, second) is null ? wide : "BIGINT[]";
    }

    /// <summary>Collects fixed result types.</summary>
    /// <returns>Types by function name.</returns>
    private static Dictionary<string, string> CreateFixed()
    {
        var types = new Dictionary<string, string>(StringComparer.Ordinal);
        Add(Text, "BAR BASE64 BIN CHR CONCAT_WS DAYNAME MONTHNAME DECODE ENUM_FIRST ENUM_LAST FORMAT FORMAT_BYTES FORMAT_SQL FORMATREADABLEDECIMALSIZE FORMATREADABLESIZE HEX");
        Add(Text, "LEFT LEFT_GRAPHEME LPAD LTRIM MD5 NFC_NORMALIZE PARSE_DIRNAME PARSE_DIRPATH PARSE_FILENAME PG_SIZE_PRETTY PRINTF REGEXP_ESCAPE REGEXP_REPLACE");
        Add(Text, "REVERSE RIGHT RIGHT_GRAPHEME RPAD RTRIM SHA1 SHA256 SPLIT_PART STRFTIME STRIP_ACCENTS SUBSTR SUBSTR_GRAPHEME SUBSTRING SUBSTRING_GRAPHEME TIMEZONE_VERSION");
        Add(Text, "TO_BASE TO_BASE64 TO_BINARY TO_HEX TRANSLATE TRIM URL_DECODE URL_ENCODE VERSION CURRENT_SETTING ARRAY_TO_STRING ARRAY_TO_STRING_COMMA_DEFAULT");
        Add($"{Text}[]", "ENUM_RANGE ENUM_RANGE_BOUNDARY PARSE_PATH REGEXP_EXTRACT_ALL REGEXP_SPLIT_TO_ARRAY SPLIT STR_SPLIT STR_SPLIT_REGEX STRING_SPLIT STRING_SPLIT_REGEX STRING_TO_ARRAY");
        Add("BOOLEAN", "CONTAINS ENDS_WITH PREFIX REGEXP_FULL_MATCH REGEXP_MATCHES STARTS_WITH SUFFIX IS_HISTOGRAM_OTHER_BIN LIKE_ESCAPE ILIKE_ESCAPE NOT_LIKE_ESCAPE NOT_ILIKE_ESCAPE");
        Add("BIGINT", "DAMERAU_LEVENSHTEIN DATE_DIFF DATE_SUB DATEDIFF DATESUB EDITDIST3 HAMMING LEVENSHTEIN MISMATCHES OCTET_LENGTH PARSE_FORMATTED_BYTES");
        Add("INTEGER", "ASCII BIT_POSITION DAYS_IN_MONTH ENUM_CODE GET_BIT INSTR LENGTH_GRAPHEME ORD POSITION STRPOS UNICODE");
        Add(Real, "JACCARD JARO_SIMILARITY JARO_WINKLER_SIMILARITY JULIAN PI RANDOM");
        Add("BLOB", "ENCODE FROM_BASE64 FROM_BINARY FROM_HEX UNBIN UNHEX");
        Add("BIT", "BITSTRING SET_BIT");
        Add("DATE", "LAST_DAY");
        Add(SqlOperatorType.Interval, "AGE NORMALIZED_INTERVAL TO_CENTURIES TO_DAYS TO_DECADES TO_HOURS TO_MICROSECONDS TO_MILLENNIA");
        Add(SqlOperatorType.Interval, "TO_MILLISECONDS TO_MINUTES TO_MONTHS TO_QUARTERS TO_SECONDS TO_WEEKS TO_YEARS");
        Add("UHUGEINT", "MD5_NUMBER");
        Add("UBIGINT", "MD5_NUMBER_LOWER MD5_NUMBER_UPPER");
        return types;

        void Add(string type, string names)
        {
            foreach (var name in names.Split(' '))
            {
                types.Add(name, type);
            }
        }
    }
}
