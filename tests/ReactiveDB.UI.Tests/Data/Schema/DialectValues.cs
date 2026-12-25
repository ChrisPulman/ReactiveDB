// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Values at the limits of the types of each engine.</summary>
internal static class DialectValues
{
    /// <summary>Text with every character that needs care in a literal.</summary>
    private const string Difficult = "it's \"quoted\" \\ back\\\nline `tick` [x] -- é 日本 %_";

    /// <summary>Exact number.</summary>
    private const decimal Exact = 12345678.9012M;

    /// <summary>The same number with the ten places that SQL Server returns for a column with ten places.</summary>
    private const decimal Padded = 12345678.9012000000M;

    /// <summary>Number that no binary fraction holds exactly.</summary>
    private const double Tenth = 0.1;

    /// <summary>Large approximate number.</summary>
    private const double Huge = 1.25e200;

    /// <summary>Declared type of exact numbers.</summary>
    private const string DecimalType = "DECIMAL(18,4)";

    /// <summary>Declared type of large whole numbers.</summary>
    private const string LongType = "BIGINT";

    /// <summary>Declared type of whole numbers in SQLite.</summary>
    private const string IntegerType = "INTEGER";

    /// <summary>Declared type of long text.</summary>
    private const string TextType = "TEXT";

    /// <summary>Declared type of dates.</summary>
    private const string DateType = "DATE";

    /// <summary>Declared type of times.</summary>
    private const string TimeType = "TIME";

    /// <summary>Declared type of truth values.</summary>
    private const string BooleanType = "BOOLEAN";

    /// <summary>Declared type of approximate numbers.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Declared type of approximate numbers in PostgreSQL.</summary>
    private const string PreciseType = "double precision";

    /// <summary>Text with a limit on every server.</summary>
    private const string ShortText = "varchar(200)";

    /// <summary>Long number on every server.</summary>
    private const string ServerLong = "bigint";

    /// <summary>Number of MySQL with single and of SQL Server with double precision.</summary>
    private const string ServerFloat = "float";

    /// <summary>Structured document.</summary>
    private const string Document = """{"a": [1, "it's"]}""";

    /// <summary>Length of time.</summary>
    private static readonly TimeSpan Duration = new(1, 30, 0);

    /// <summary>Date with a time.</summary>
    private static readonly DateTime Moment = new DateTime(2024, 2, 29, 23, 59, 58, DateTimeKind.Unspecified).AddMicroseconds(123_456);

    /// <summary>Point in time.</summary>
    private static readonly DateTimeOffset Instant = new(Moment, TimeSpan.Zero);

    /// <summary>The same instant in another time zone.</summary>
    private static readonly DateTimeOffset Western = Instant.ToOffset(TimeSpan.FromHours(-5));

    /// <summary>Day and time without parts of a millisecond.</summary>
    private static readonly DateTime Rounded = Moment.AddMicroseconds(-456);

    /// <summary>Unique identifier.</summary>
    private static readonly Guid Identifier = new("0f8fad5b-d9cb-469f-a165-70867728950e");

    /// <summary>Bytes at the limits of signed and unsigned numbers.</summary>
    private static readonly byte[] Bytes = [0, 1, 127, 128, 255];

    /// <summary>Lists the values of an engine.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Each value with its declared type.</returns>
    internal static IReadOnlyList<(string Type, object Value)> For(DialectEngine engine) => engine switch
    {
        DialectEngine.Native => Native(),
        DialectEngine.Sqlite => Sqlite(),
        DialectEngine.PostgreSql => PostgreSql(),
        DialectEngine.MySql => MySql(),
        _ => SqlServer(),
    };

    /// <summary>Lists the values of the ReactiveDB engine.</summary>
    /// <returns>The values.</returns>
    private static (string Type, object Value)[] Native() =>
    [
        ("VARCHAR", Difficult), ("VARCHAR", string.Empty), ("TINYINT", sbyte.MinValue), ("UTINYINT", byte.MaxValue), ("SMALLINT", short.MinValue), ("USMALLINT", ushort.MaxValue),
        (IntegerType, int.MinValue), ("UINTEGER", uint.MaxValue), (LongType, long.MinValue), (LongType, long.MaxValue), ("UBIGINT", ulong.MaxValue), ("HUGEINT", Int128.MinValue),
        ("UHUGEINT", UInt128.MaxValue), ("BIGNUM", BigInteger.Parse("100000000000000000000000000000000000000000000000007", CultureInfo.InvariantCulture)),
        (DecimalType, Exact), (DecimalType, -Exact), (DoubleType, Tenth), (DoubleType, double.MaxValue),
        (DoubleType, double.Epsilon), (DoubleType, double.NegativeInfinity), ("FLOAT", (float)Tenth), ("FLOAT", float.PositiveInfinity), (BooleanType, true), (BooleanType, false),
        (DateType, DateOnly.FromDateTime(Moment)), (TimeType, TimeOnly.FromDateTime(Moment)), ("TIMESTAMP", Moment), ("TIMESTAMPTZ", Instant), ("UUID", Identifier), ("BLOB", Bytes),
        ("INTERVAL", Duration), ("JSON", Document),
    ];

    /// <summary>Lists the values of SQLite.</summary>
    /// <returns>The values.</returns>
    private static (string Type, object Value)[] Sqlite() =>
    [
        (TextType, Difficult), (TextType, "zero\0inside"), (IntegerType, long.MinValue), (IntegerType, long.MaxValue), ("NUMERIC", Exact), ("REAL", Tenth), ("REAL", Huge),
        ("REAL", double.PositiveInfinity), ("BLOB", Bytes), (BooleanType, true), (DateType, DateOnly.FromDateTime(Moment)), (TimeType, TimeOnly.FromDateTime(Moment)),
        ("DATETIME", Moment), ("DATETIME", Instant), (TextType, Identifier),
    ];

    /// <summary>Lists the values of PostgreSQL.</summary>
    /// <returns>The values.</returns>
    private static (string Type, object Value)[] PostgreSql() =>
    [
        ("text", Difficult), (ShortText, Difficult), ("smallint", short.MinValue), ("integer", int.MinValue), (ServerLong, long.MinValue), ("numeric(18,4)", Exact), (PreciseType, Tenth),
        (PreciseType, Huge), (PreciseType, double.NegativeInfinity), ("real", (float)Tenth), ("boolean", true), ("date", DateOnly.FromDateTime(Moment)), ("date", DateOnly.MaxValue),
        ("time", TimeOnly.FromDateTime(Moment)), ("timestamp", Moment), ("timestamp", DateTime.MinValue), ("timestamptz", Instant), ("timestamptz", DateTime.SpecifyKind(Moment, DateTimeKind.Utc)),
        ("uuid", Identifier), ("bytea", Bytes), ("interval", -Duration), ("jsonb", Document), ("json", """{"a": 1}"""), ("integer[]", new[] { 0, 1 }),
        ("text[]", new[] { Difficult, string.Empty }), ("xml", "<a>1</a>"),
    ];

    /// <summary>Lists the values of MySQL.</summary>
    /// <returns>The values.</returns>
    private static (string Type, object Value)[] MySql() =>
    [
        ("text", Difficult), (ShortText, Difficult), ("int", int.MinValue), (ServerLong, long.MinValue), ("bigint unsigned", ulong.MaxValue), ("decimal(18,4)", Exact), ("double", Tenth),
        ("double", Huge), (ServerFloat, (float)Tenth), ("boolean", true), ("date", DateOnly.FromDateTime(Moment)), ("datetime(6)", Moment), ("time(6)", -Duration),
        ("time(6)", TimeSpan.FromDays(1) + Duration),
        ("char(36)", Identifier), ("blob", Bytes), ("json", Document),
    ];

    /// <summary>Lists the values of SQL Server.</summary>
    /// <returns>The values.</returns>
    private static (string Type, object Value)[] SqlServer() =>
    [
        ("nvarchar(200)", Difficult), (ShortText, "it's plain \\\n[text]"), ("nvarchar(max)", Difficult), ("tinyint", byte.MaxValue), ("smallint", short.MinValue), ("int", int.MinValue),
        (ServerLong, long.MinValue), ("decimal(18,4)", Exact), ("decimal(38,10)", -Padded), ("money", Exact), (ServerFloat, Tenth), (ServerFloat, Huge), ("real", (float)Tenth), ("bit", true),
        ("date", DateOnly.FromDateTime(Moment)), ("date", DateOnly.MaxValue), ("time(7)", TimeOnly.FromDateTime(Moment)), ("datetime2(7)", Moment), ("datetime2(7)", DateTime.MinValue),
        ("datetime2(3)", Rounded),
        ("datetime", new DateTime(2024, 2, 29, 23, 59, 58, 123, DateTimeKind.Unspecified)),
        ("smalldatetime", new DateTime(2024, 2, 29, 23, 59, 0, DateTimeKind.Unspecified)),
        ("datetimeoffset(7)", Instant), ("datetimeoffset(7)", Western), ("uniqueidentifier", Identifier), ("varbinary(max)", Bytes), ("binary(5)", Bytes),
        ("xml", "<a>1</a>"),
    ];
}
