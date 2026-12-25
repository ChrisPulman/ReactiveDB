// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Numerics;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Finds the rules for a declared column type in each kind of source.</summary>
internal static class ColumnFormats
{
    /// <summary>Digits of a decimal type declared without arguments in ReactiveDB.</summary>
    private const int NativePrecision = 18;

    /// <summary>Decimals of a decimal type declared without arguments in ReactiveDB.</summary>
    private const int NativeScale = 3;

    /// <summary>Digits of a decimal type declared without arguments in MySQL.</summary>
    private const int MySqlPrecision = 10;

    /// <summary>Digits of a decimal type declared without arguments in SQL Server.</summary>
    private const int SqlServerPrecision = 18;

    /// <summary>Digits of the SQL Server money type.</summary>
    private const int MoneyPrecision = 19;

    /// <summary>Digits of the SQL Server smallmoney type.</summary>
    private const int SmallMoneyPrecision = 10;

    /// <summary>Decimals of the SQL Server money types.</summary>
    private const int MoneyScale = 4;

    /// <summary>Length of the text form of a UUID.</summary>
    private const int IdentifierLength = 36;

    /// <summary>Largest number of hours in the MySQL TIME type.</summary>
    private const int MaximumHours = 838;

    /// <summary>Last hour of a day.</summary>
    private const int LastHour = 23;

    /// <summary>First year of the MySQL YEAR type.</summary>
    private const int FirstYear = 1901;

    /// <summary>Last year of the MySQL YEAR type.</summary>
    private const int LastYear = 2155;

    /// <summary>Text without a limit.</summary>
    private static readonly ColumnFormat Text = new(ValueKind.Text, typeof(string));

    /// <summary>True or false.</summary>
    private static readonly ColumnFormat Boolean = new(ValueKind.Boolean, typeof(bool));

    /// <summary>Exact numbers without a limit.</summary>
    private static readonly ColumnFormat Number = new(ValueKind.Number, typeof(decimal));

    /// <summary>Double precision numbers.</summary>
    private static readonly ColumnFormat Real = new(ValueKind.Real, typeof(double));

    /// <summary>Single precision numbers.</summary>
    private static readonly ColumnFormat Single = new(ValueKind.Real, typeof(float));

    /// <summary>Calendar dates.</summary>
    private static readonly ColumnFormat Date = new(ValueKind.Date, typeof(DateOnly));

    /// <summary>Calendar dates that the driver returns with a midnight time.</summary>
    private static readonly ColumnFormat DateAndMidnight = new(ValueKind.Date, typeof(DateTime));

    /// <summary>Times of day.</summary>
    private static readonly ColumnFormat Time = new(ValueKind.Time, typeof(TimeOnly));

    /// <summary>MySQL times, which are durations of up to 838 hours.</summary>
    private static readonly ColumnFormat Duration = new(ValueKind.Time, typeof(TimeSpan)) { Minimum = -MaximumHours, Maximum = MaximumHours };

    /// <summary>SQL Server times of day, which the driver returns as a duration.</summary>
    private static readonly ColumnFormat DayTime = new(ValueKind.Time, typeof(TimeSpan)) { Maximum = LastHour };

    /// <summary>Dates with a time.</summary>
    private static readonly ColumnFormat Timestamp = new(ValueKind.Timestamp, typeof(DateTime));

    /// <summary>Points in time that keep an offset.</summary>
    private static readonly ColumnFormat Instant = new(ValueKind.Instant, typeof(DateTimeOffset));

    /// <summary>Points in time that the driver returns in UTC.</summary>
    private static readonly ColumnFormat UtcInstant = new(ValueKind.Instant, typeof(DateTime));

    /// <summary>UUID values.</summary>
    private static readonly ColumnFormat Identifier = new(ValueKind.Identifier, typeof(Guid));

    /// <summary>Bytes without a limit.</summary>
    private static readonly ColumnFormat Binary = new(ValueKind.Binary, typeof(byte[]));

    /// <summary>JSON documents.</summary>
    private static readonly ColumnFormat Json = new(ValueKind.Json, typeof(string));

    /// <summary>Lists, structures and maps.</summary>
    private static readonly ColumnFormat Nested = new(ValueKind.Nested, typeof(object));

    /// <summary>Maps, whose keys can have any type.</summary>
    private static readonly ColumnFormat Map = new(ValueKind.Nested, typeof(KeyValuePair<object, object?>));

    /// <summary>Text converted by the source.</summary>
    private static readonly ColumnFormat Converted = new(ValueKind.Converted, typeof(string));

    /// <summary>Values that keep their own type.</summary>
    private static readonly ColumnFormat Untyped = new(ValueKind.Untyped, typeof(object));

    /// <summary>Values that cannot be typed.</summary>
    private static readonly ColumnFormat Fixed = new(ValueKind.Fixed, typeof(object));

    /// <summary>ReactiveDB types.</summary>
    private static readonly FrozenDictionary<string, ColumnFormat> Native = new Dictionary<string, ColumnFormat>(StringComparer.Ordinal)
    {
        ["BOOLEAN"] = Boolean,
        ["TINYINT"] = Whole(typeof(sbyte), sbyte.MinValue, sbyte.MaxValue),
        ["SMALLINT"] = Whole(typeof(short), short.MinValue, short.MaxValue),
        ["INTEGER"] = Whole(typeof(int), int.MinValue, int.MaxValue),
        ["BIGINT"] = Whole(typeof(long), long.MinValue, long.MaxValue),
        ["HUGEINT"] = Whole(typeof(Int128), Int128.MinValue, Int128.MaxValue),
        ["UTINYINT"] = Whole(typeof(byte), byte.MinValue, byte.MaxValue),
        ["USMALLINT"] = Whole(typeof(ushort), ushort.MinValue, ushort.MaxValue),
        ["UINTEGER"] = Whole(typeof(uint), uint.MinValue, uint.MaxValue),
        ["UBIGINT"] = Whole(typeof(ulong), ulong.MinValue, ulong.MaxValue),
        ["UHUGEINT"] = Whole(typeof(UInt128), UInt128.MinValue, UInt128.MaxValue),
        ["FLOAT"] = Single,
        ["DOUBLE"] = Real,
        ["DECIMAL"] = Number with { Precision = NativePrecision, Scale = NativeScale },
        ["VARCHAR"] = Text,
        ["BLOB"] = Binary,
        ["UUID"] = Identifier,
        ["DATE"] = Date,
        ["TIME"] = Time,
        ["TIMESTAMP"] = Timestamp,
        ["TIMESTAMPTZ"] = Instant,
        ["TIMESTAMP WITH TIME ZONE"] = Instant,
        ["JSON"] = Json,
        ["STRUCT"] = Nested,
        ["MAP"] = Map,
        ["UNION"] = Fixed,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>PostgreSQL types as the catalog writes them. Any other type is converted from text by the server.</summary>
    private static readonly FrozenDictionary<string, ColumnFormat> PostgreSql = new Dictionary<string, ColumnFormat>(StringComparer.Ordinal)
    {
        ["BOOLEAN"] = Boolean,
        ["SMALLINT"] = Whole(typeof(short), short.MinValue, short.MaxValue),
        ["INTEGER"] = Whole(typeof(int), int.MinValue, int.MaxValue),
        ["BIGINT"] = Whole(typeof(long), long.MinValue, long.MaxValue),
        ["REAL"] = Single,
        ["DOUBLE PRECISION"] = Real,
        ["NUMERIC"] = Number,
        ["TEXT"] = Text,
        ["CHARACTER VARYING"] = Text,
        ["VARCHAR"] = Text,
        ["CHARACTER"] = Text,
        ["BYTEA"] = Binary,
        ["UUID"] = Identifier,
        ["DATE"] = Date,
        ["TIME WITHOUT TIME ZONE"] = Time,
        ["TIME"] = Time,
        ["TIMESTAMP WITHOUT TIME ZONE"] = Timestamp,
        ["TIMESTAMP"] = Timestamp,
        ["TIMESTAMP WITH TIME ZONE"] = UtcInstant,
        ["TIMESTAMPTZ"] = UtcInstant,
        ["JSON"] = Json,
        ["JSONB"] = Json,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>MySQL and MariaDB types.</summary>
    private static readonly FrozenDictionary<string, ColumnFormat> MySql = new Dictionary<string, ColumnFormat>(StringComparer.Ordinal)
    {
        ["TINYINT"] = Whole(typeof(sbyte), sbyte.MinValue, sbyte.MaxValue),
        ["TINYINT UNSIGNED"] = Whole(typeof(byte), byte.MinValue, byte.MaxValue),
        ["SMALLINT"] = Whole(typeof(short), short.MinValue, short.MaxValue),
        ["SMALLINT UNSIGNED"] = Whole(typeof(ushort), ushort.MinValue, ushort.MaxValue),
        ["MEDIUMINT"] = Whole(typeof(int), -0x800000, 0x7fffff),
        ["MEDIUMINT UNSIGNED"] = Whole(typeof(uint), 0, 0xffffff),
        ["INT"] = Whole(typeof(int), int.MinValue, int.MaxValue),
        ["INT UNSIGNED"] = Whole(typeof(uint), uint.MinValue, uint.MaxValue),
        ["BIGINT"] = Whole(typeof(long), long.MinValue, long.MaxValue),
        ["BIGINT UNSIGNED"] = Whole(typeof(ulong), ulong.MinValue, ulong.MaxValue),
        ["YEAR"] = Whole(typeof(int), FirstYear, LastYear),
        ["FLOAT"] = Single,
        ["DOUBLE"] = Real,
        ["DECIMAL"] = Number with { Precision = MySqlPrecision },
        ["CHAR"] = Text,
        ["VARCHAR"] = Text,
        ["TINYTEXT"] = Text,
        ["TEXT"] = Text,
        ["MEDIUMTEXT"] = Text,
        ["LONGTEXT"] = Text,
        ["SET"] = Converted,
        ["BINARY"] = Binary,
        ["VARBINARY"] = Binary,
        ["TINYBLOB"] = Binary,
        ["BLOB"] = Binary,
        ["MEDIUMBLOB"] = Binary,
        ["LONGBLOB"] = Binary,
        ["UUID"] = Identifier,
        ["DATE"] = DateAndMidnight,
        ["TIME"] = Duration,
        ["DATETIME"] = Timestamp,
        ["TIMESTAMP"] = Timestamp,
        ["JSON"] = Json,
        ["GEOMETRY"] = Fixed,
        ["POINT"] = Fixed,
        ["LINESTRING"] = Fixed,
        ["POLYGON"] = Fixed,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>SQL Server types.</summary>
    private static readonly FrozenDictionary<string, ColumnFormat> SqlServer = new Dictionary<string, ColumnFormat>(StringComparer.Ordinal)
    {
        ["BIT"] = Boolean,
        ["TINYINT"] = Whole(typeof(byte), byte.MinValue, byte.MaxValue),
        ["SMALLINT"] = Whole(typeof(short), short.MinValue, short.MaxValue),
        ["INT"] = Whole(typeof(int), int.MinValue, int.MaxValue),
        ["BIGINT"] = Whole(typeof(long), long.MinValue, long.MaxValue),
        ["REAL"] = Single,
        ["FLOAT"] = Real,
        ["DECIMAL"] = Number with { Precision = SqlServerPrecision },
        ["NUMERIC"] = Number with { Precision = SqlServerPrecision },
        ["MONEY"] = Number with { Precision = MoneyPrecision, Scale = MoneyScale },
        ["SMALLMONEY"] = Number with { Precision = SmallMoneyPrecision, Scale = MoneyScale },
        ["CHAR"] = Text,
        ["VARCHAR"] = Text,
        ["TEXT"] = Text,
        ["NCHAR"] = Text,
        ["NVARCHAR"] = Text,
        ["NTEXT"] = Text,
        ["SYSNAME"] = Text,
        ["XML"] = Text,
        ["BINARY"] = Binary,
        ["VARBINARY"] = Binary,
        ["IMAGE"] = Binary,
        ["UNIQUEIDENTIFIER"] = Identifier,
        ["DATE"] = DateAndMidnight,
        ["TIME"] = DayTime,
        ["SMALLDATETIME"] = Timestamp,
        ["DATETIME"] = Timestamp,
        ["DATETIME2"] = Timestamp,
        ["DATETIMEOFFSET"] = Instant,
        ["ROWVERSION"] = Fixed,
        ["TIMESTAMP"] = Fixed,
        ["GEOGRAPHY"] = Converted with { IsBuiltIn = true },
        ["GEOMETRY"] = Converted with { IsBuiltIn = true },
        ["HIERARCHYID"] = Converted with { IsBuiltIn = true },
        ["SQL_VARIANT"] = Untyped with { HasExactTypes = true },
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Other spellings of types, shared by the sources that accept them.</summary>
    private static readonly FrozenDictionary<string, string> Synonyms = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["BOOL"] = "BOOLEAN",
        ["INT"] = "INTEGER",
        ["INTEGER"] = "INT",
        ["INTEGER UNSIGNED"] = "INT UNSIGNED",
        ["DEC"] = "DECIMAL",
        ["NUMERIC"] = "DECIMAL",
        ["DECIMAL"] = "NUMERIC",
        ["REAL"] = "FLOAT",
        ["DOUBLE PRECISION"] = "DOUBLE",
        ["CHAR"] = "VARCHAR",
        ["TEXT"] = "VARCHAR",
        ["STRING"] = "VARCHAR",
        ["BYTEA"] = "BLOB",
        ["VARBINARY"] = "BLOB",
        ["DATETIME"] = "TIMESTAMP",
        ["BPCHAR"] = "CHARACTER",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Finds the rules for a column.</summary>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <param name="column">Column.</param>
    /// <returns>The rules of the stored values.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ColumnFormat For(ProviderDialect? provider, ColumnModel column) => For(provider, column.Storage ?? column.Type);

    /// <summary>Finds the rules for a type.</summary>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <param name="type">Declared type as the source writes it.</param>
    /// <returns>The rules. An unknown type accepts text that the source converts.</returns>
    internal static ColumnFormat For(ProviderDialect? provider, string type)
    {
        var declared = DeclaredType.Parse(type);
        if (ReferenceEquals(provider, ProviderDialect.Sqlite))
        {
            return Sqlite(declared.Name);
        }

        if (declared.Name is "ENUM" && provider is not null)
        {
            return new(ValueKind.Choice, typeof(string)) { Choices = declared.Arguments };
        }

        if (ReferenceEquals(provider, ProviderDialect.MySql) && ForMySql(declared) is { } special)
        {
            return special;
        }

        return declared.IsList && provider is null ? Nested : ByName(provider, declared);
    }

    /// <summary>Finds the rules for a type name or one of its other spellings.</summary>
    /// <param name="provider">Relational adapter, or null for ReactiveDB.</param>
    /// <param name="declared">Declared type.</param>
    /// <returns>The rules.</returns>
    private static ColumnFormat ByName(ProviderDialect? provider, DeclaredType declared)
    {
        var formats = provider is null ? Native : Server(provider);
        var name = declared.Name.Replace(" ZEROFILL", string.Empty, StringComparison.Ordinal);
        var format = formats.GetValueOrDefault(name) ?? (Synonyms.TryGetValue(name, out var other) ? formats.GetValueOrDefault(other) : null);
        return format is null ? Converted : Limit(format, declared);
    }

    /// <summary>Selects the types of a server.</summary>
    /// <param name="provider">Relational adapter.</param>
    /// <returns>Rules by type name.</returns>
    private static FrozenDictionary<string, ColumnFormat> Server(ProviderDialect provider)
    {
        if (ReferenceEquals(provider, ProviderDialect.PostgreSql))
        {
            return PostgreSql;
        }

        return ReferenceEquals(provider, ProviderDialect.MySql) ? MySql : SqlServer;
    }

    /// <summary>Creates rules for whole numbers.</summary>
    /// <param name="storage">CLR type.</param>
    /// <param name="minimum">Smallest value.</param>
    /// <param name="maximum">Largest value.</param>
    /// <returns>The rules.</returns>
    private static ColumnFormat Whole(Type storage, BigInteger minimum, BigInteger maximum) => new(ValueKind.Integer, storage) { Minimum = minimum, Maximum = maximum };

    /// <summary>Applies the declared length or precision.</summary>
    /// <param name="format">Rules of the type name.</param>
    /// <param name="declared">Declared type.</param>
    /// <returns>The complete rules.</returns>
    private static ColumnFormat Limit(ColumnFormat format, DeclaredType declared) => format.Kind switch
    {
        ValueKind.Number when declared.Number(0) != 0 => format with { Precision = declared.Number(0), Scale = declared.Number(1) },
        ValueKind.Text or ValueKind.Binary => format with { Length = declared.Number(0) },
        _ => format,
    };

    /// <summary>Recognizes MySQL types whose arguments change their meaning.</summary>
    /// <param name="declared">Declared type.</param>
    /// <returns>The rules, or null for an ordinary type.</returns>
    private static ColumnFormat? ForMySql(DeclaredType declared) => declared.Name switch
    {
        "BIT" => Whole(typeof(ulong), 0, (BigInteger.One << Math.Max(declared.Number(0), 1)) - 1),
        "BOOL" or "BOOLEAN" => Boolean,
        "TINYINT" when declared.Number(0) == 1 => Boolean,
        "CHAR" when declared.Number(0) == IdentifierLength => Identifier,
        _ => null,
    };

    /// <summary>Applies the SQLite rules for declared types, which can be any text.</summary>
    /// <param name="name">Uppercase type name.</param>
    /// <returns>The rules, whose storage type is one that SQLite keeps.</returns>
    private static ColumnFormat Sqlite(string name) => SqliteTime(name) ?? SqliteNumber(name) ?? name switch
    {
        "UUID" or "GUID" or "UNIQUEIDENTIFIER" => new(ValueKind.Identifier, typeof(string)),
        "JSON" => Json,
        _ when name.Length == 0 || name.Contains("BLOB", StringComparison.Ordinal) => Untyped,
        _ when ContainsAny(name, "CHAR", "CLOB", "TEXT", "STRING") => Text,
        _ => new(ValueKind.Number, typeof(double)),
    };

    /// <summary>Recognizes SQLite dates, which are stored as ISO text.</summary>
    /// <param name="name">Uppercase type name.</param>
    /// <returns>The rules, or null for another type.</returns>
    private static ColumnFormat? SqliteTime(string name) => name switch
    {
        "DATE" => new(ValueKind.Date, typeof(string)),
        "TIME" => new(ValueKind.Time, typeof(string)),
        "DATETIME" or "TIMESTAMP" => new(ValueKind.Timestamp, typeof(string)),
        _ => null,
    };

    /// <summary>Recognizes SQLite numbers by the words in their name.</summary>
    /// <param name="name">Uppercase type name.</param>
    /// <returns>The rules, or null for another type.</returns>
    private static ColumnFormat? SqliteNumber(string name)
    {
        if (name.StartsWith("BOOL", StringComparison.Ordinal))
        {
            return new(ValueKind.Boolean, typeof(long));
        }

        if (name.Contains("INT", StringComparison.Ordinal))
        {
            return Whole(typeof(long), long.MinValue, long.MaxValue);
        }

        return ContainsAny(name, "REAL", "FLOA", "DOUB") ? Real : null;
    }

    /// <summary>Searches for several words.</summary>
    /// <param name="name">Searched text.</param>
    /// <param name="words">Words.</param>
    /// <returns>Whether one of them occurs.</returns>
    private static bool ContainsAny(string name, params ReadOnlySpan<string> words)
    {
        foreach (var word in words)
        {
            if (name.Contains(word, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
