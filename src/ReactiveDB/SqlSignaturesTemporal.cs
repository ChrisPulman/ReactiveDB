// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Registers stable temporal scalar signatures.</summary>
internal static class SqlSignaturesTemporal
{
    /// <summary>SQL signature metadata.</summary>
    private const string CatalogDayAny = "day:ANY";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogHourAny = "hour:ANY";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogMakeTimestamptz = "make_timestamptz";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogMinuteAny = "minute:ANY";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogMonthAny = "month:ANY";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogSecondAny = "second:ANY";

    /// <summary>SQL signature metadata.</summary>
    private const string CatalogYearAny = "year:ANY";

    /// <summary>Polymorphic SQL type.</summary>
    private const string Any = "ANY";

    /// <summary>Generic polymorphic operand.</summary>
    private const string Value = "value:ANY";

    /// <summary>SQL interval type.</summary>
    private const string Interval = "INTERVAL";

    /// <summary>SQL date type.</summary>
    private const string Date = "DATE";

    /// <summary>SQL time-zone-aware timestamp type.</summary>
    private const string ZonedTimestamp = "TIMESTAMP WITH TIME ZONE";

    /// <summary>Registers temporal arithmetic, constructors and calendar extraction.</summary>
    /// <param name="registry">Signature collection.</param>
    internal static void Register(SqlSignatureRegistry registry)
    {
        RegisterExtraction(registry);
        RegisterConstruction(registry);
        RegisterArithmetic(registry);
    }

    /// <summary>Registers temporal extraction and label functions.</summary>
    /// <param name="registry">Signature collection.</param>
    private static void RegisterExtraction(SqlSignatureRegistry registry)
    {
        registry.Scalar("dayname monthname", "VARCHAR", Value);
        registry.Scalar("last_day", Date, Value);
        registry.Scalar("days_in_month", "INTEGER", Value);
        registry.Scalar("julian", "DOUBLE", Value);
        registry.Scalar("era millennium century decade year quarter month day hour minute second millisecond microsecond", Any, Value);
        registry.Scalar("week w weeks weekofyear isoyear yearweek dow dayofweek weekday isodow doy dayofyear", Any, Value);
        registry.Scalar("date_part datepart", Any, "part:ANY", Value);
        registry.Scalar("date_trunc datetrunc", Any, "part:VARCHAR", Value);
        registry.Scalar("epoch", "DOUBLE", Value);
        registry.Scalar("epoch_ms", Any, Value);
        registry.Scalar("epoch_us epoch_ns", "BIGINT", Value);
        registry.Scalar("to_timestamp", ZonedTimestamp, "seconds:ANY");
    }

    /// <summary>Registers date and clock constructors.</summary>
    /// <param name="registry">Signature collection.</param>
    private static void RegisterConstruction(SqlSignatureRegistry registry)
    {
        const string year = CatalogYearAny;
        const string month = CatalogMonthAny;
        const string day = CatalogDayAny;
        const string hour = CatalogHourAny;
        const string minute = CatalogMinuteAny;
        const string second = CatalogSecondAny;
        registry.Scalar("make_date", Date, Value);
        registry.Scalar("make_date", Date, year, month, day);
        registry.Scalar("make_time", "TIME", hour, minute, second);
        registry.Scalar("make_timestamp", "TIMESTAMP", Value);
        registry.Scalar("make_timestamp_ms", "TIMESTAMP_MS", Value);
        registry.Scalar("make_timestamp_ns", "TIMESTAMP_NS", Value);
        registry.Scalar(CatalogMakeTimestamptz, ZonedTimestamp, Value);
        registry.Scalar("make_timestamp", "TIMESTAMP", year, month, day, hour, minute, second);
        registry.Scalar(CatalogMakeTimestamptz, ZonedTimestamp, year, month, day, hour, minute, second);
        registry.Scalar(CatalogMakeTimestamptz, ZonedTimestamp, year, month, day, hour, minute, second, "zone:VARCHAR");
    }

    /// <summary>Registers calendar arithmetic and zone conversion.</summary>
    /// <param name="registry">Signature collection.</param>
    private static void RegisterArithmetic(SqlSignatureRegistry registry)
    {
        registry.Scalar("age", Interval, "end:ANY", "start:ANY");
        registry.Scalar("date_diff datediff date_sub datesub", "BIGINT", "part:VARCHAR", "start:ANY", "end:ANY");
        registry.Scalar("date_add", Any, "date:ANY", "offset:ANY");
        registry.Scalar("timezone", Any, "zone:VARCHAR", Value);
        registry.Scalar("time_bucket", Any, "width:INTERVAL", Value);
        registry.Scalar("time_bucket", Any, "width:INTERVAL", Value, "alignment:ANY");
    }
}
