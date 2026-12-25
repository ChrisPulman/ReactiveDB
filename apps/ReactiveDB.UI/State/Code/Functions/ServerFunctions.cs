// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Describes common functions of other databases, whose catalogs do not explain them or do not list them at all.</summary>
internal static class ServerFunctions
{
    /// <summary>Functions of SQLite.</summary>
    internal const string Sqlite = """
        #Aggregate
        count(value) -> INTEGER|Counts rows, or the values that are not null.
        sum(value) -> ANY|Adds the values that are not null.
        total(value) -> REAL|Adds values and returns 0 without rows.
        avg(value) -> REAL|Returns the mean of the values.
        group_concat(value, separator) -> TEXT|Joins the values of a group.
        #Conditional
        coalesce(value, ...) -> ANY|Returns the first value that is not null.
        ifnull(value, other) -> ANY|Returns the second value when the first one is null.
        iif(condition, then, else) -> ANY|Returns one of two values.
        nullif(value, other) -> ANY|Returns null when both values are equal.
        #Text
        length(text) -> INTEGER|Counts the characters of a text.
        lower(text) -> TEXT|Converts a text to small letters.
        upper(text) -> TEXT|Converts a text to capital letters.
        trim(text, characters) -> TEXT|Removes blanks or other characters at both ends.
        substr(text, start, length) -> TEXT|Returns a part of a text. The first character is 1.
        instr(text, search) -> INTEGER|Returns the place of a text in another one.
        replace(text, from, to) -> TEXT|Replaces every occurrence of a text.
        printf(format, value, ...) -> TEXT|Writes values into the percent marks of a text.
        #Number
        abs(number) -> ANY|Returns a number without its sign.
        round(number, digits) -> REAL|Rounds a number to the given digits after the decimal point.
        random() -> INTEGER|Returns a random number.
        #Date and time
        date(time, modifier, ...) -> TEXT|Returns a date as YYYY-MM-DD.
        time(time, modifier, ...) -> TEXT|Returns a time as HH:MM:SS.
        datetime(time, modifier, ...) -> TEXT|Returns a date with its time.
        julianday(time, modifier, ...) -> REAL|Returns the number of days since noon in Greenwich on November 24, 4714 B.C.
        strftime(format, time, modifier, ...) -> TEXT|Writes a date with a format.
        #JSON
        json_extract(json, path, ...) -> ANY|Returns a part of a JSON value.
        json_each(json, path) -> TABLE|Returns a row for each member of a JSON value.
        #Window
        row_number() -> INTEGER|Numbers the rows of a window from 1.
        rank() -> INTEGER|Ranks rows with gaps after equal values.
        lag(value, offset, default) -> ANY|Returns a value from an earlier row of the window.
        lead(value, offset, default) -> ANY|Returns a value from a later row of the window.
        """;

    /// <summary>Functions that are part of the grammar of PostgreSQL. The others are read with their descriptions.</summary>
    internal const string PostgreSql = """
        #Conditional
        coalesce(value, ...) -> ANY|Returns the first value that is not null.
        nullif(value, other) -> ANY|Returns null when both values are equal.
        greatest(value, ...) -> ANY|Returns the largest of its arguments.
        least(value, ...) -> ANY|Returns the smallest of its arguments.
        #Text
        substring(text FROM start FOR length) -> text|Returns a part of a text.
        position(search IN text) -> integer|Returns the place of a text in another one.
        trim(BOTH characters FROM text) -> text|Removes characters at both ends.
        #Date and time
        extract(part FROM date) -> numeric|Returns a part of a date, such as year, month or hour.
        """;

    /// <summary>Functions of MySQL and MariaDB.</summary>
    internal const string MySql = """
        #Aggregate
        COUNT(value) -> BIGINT|Counts rows, or the values that are not null.
        SUM(value) -> DECIMAL|Adds the values that are not null.
        AVG(value) -> DECIMAL|Returns the mean of the values.
        MIN(value) -> ANY|Returns the smallest value.
        MAX(value) -> ANY|Returns the largest value.
        GROUP_CONCAT(value) -> TEXT|Joins the values of a group. SEPARATOR changes the comma.
        #Conditional
        COALESCE(value, ...) -> ANY|Returns the first value that is not null.
        IFNULL(value, other) -> ANY|Returns the second value when the first one is null.
        IF(condition, then, else) -> ANY|Returns one of two values.
        NULLIF(value, other) -> ANY|Returns null when both values are equal.
        GREATEST(value, ...) -> ANY|Returns the largest of its arguments.
        LEAST(value, ...) -> ANY|Returns the smallest of its arguments.
        #Text
        CONCAT(value, ...) -> TEXT|Joins values as text. A null makes the result null.
        CONCAT_WS(separator, value, ...) -> TEXT|Joins values with a separator and ignores nulls.
        CHAR_LENGTH(text) -> INT|Counts the characters of a text.
        LOWER(text) -> TEXT|Converts a text to small letters.
        UPPER(text) -> TEXT|Converts a text to capital letters.
        TRIM(text) -> TEXT|Removes blanks at both ends.
        SUBSTRING(text, start, length) -> TEXT|Returns a part of a text. The first character is 1.
        LEFT(text, length) -> TEXT|Returns the start of a text.
        RIGHT(text, length) -> TEXT|Returns the end of a text.
        LOCATE(search, text, start) -> INT|Returns the place of a text in another one.
        REPLACE(text, from, to) -> TEXT|Replaces every occurrence of a text.
        LPAD(text, length, fill) -> TEXT|Fills a text at its start.
        RPAD(text, length, fill) -> TEXT|Fills a text at its end.
        REGEXP_REPLACE(text, pattern, replacement) -> TEXT|Replaces matches of a regular expression.
        #Number
        ABS(number) -> ANY|Returns a number without its sign.
        ROUND(number, digits) -> ANY|Rounds a number to the given digits after the decimal point.
        FLOOR(number) -> BIGINT|Rounds a number down.
        CEILING(number) -> BIGINT|Rounds a number up.
        MOD(number, divisor) -> ANY|Returns the rest of a division.
        POWER(number, exponent) -> DOUBLE|Raises a number to a power.
        RAND(seed) -> DOUBLE|Returns a random number from 0 to 1.
        #Date and time
        NOW() -> DATETIME|Returns the present date and time.
        CURDATE() -> DATE|Returns the present date.
        DATE_FORMAT(date, format) -> TEXT|Writes a date with a format.
        STR_TO_DATE(text, format) -> DATETIME|Reads a date with a format.
        DATE_ADD(date, interval) -> DATETIME|Adds an interval, such as INTERVAL 1 DAY.
        DATE_SUB(date, interval) -> DATETIME|Subtracts an interval, such as INTERVAL 1 DAY.
        DATEDIFF(end, start) -> INT|Counts the days between two dates.
        TIMESTAMPDIFF(unit, start, end) -> BIGINT|Counts whole units between two dates.
        YEAR(date) -> INT|Returns the year of a date.
        MONTH(date) -> INT|Returns the month of a date.
        DAY(date) -> INT|Returns the day of a date.
        #JSON
        JSON_EXTRACT(json, path, ...) -> JSON|Returns a part of a JSON value.
        JSON_OBJECT(key, value, ...) -> JSON|Creates a JSON object.
        JSON_ARRAY(value, ...) -> JSON|Creates a JSON array.
        #Window
        ROW_NUMBER() -> BIGINT|Numbers the rows of a window from 1.
        RANK() -> BIGINT|Ranks rows with gaps after equal values.
        LAG(value, offset, default) -> ANY|Returns a value from an earlier row of the window.
        LEAD(value, offset, default) -> ANY|Returns a value from a later row of the window.
        #Session
        DATABASE() -> TEXT|Returns the name of the selected database.
        LAST_INSERT_ID() -> BIGINT|Returns the number that was created last for a new row.
        UUID() -> CHAR(36)|Creates an identifier.
        VERSION() -> TEXT|Returns the version of the server.
        """;

    /// <summary>Functions of SQL Server.</summary>
    internal const string SqlServer = """
        #Aggregate
        COUNT(value) -> int|Counts rows, or the values that are not null.
        COUNT_BIG(value) -> bigint|Counts rows without the limit of int.
        SUM(value) -> ANY|Adds the values that are not null.
        AVG(value) -> ANY|Returns the mean of the values.
        MIN(value) -> ANY|Returns the smallest value.
        MAX(value) -> ANY|Returns the largest value.
        STRING_AGG(value, separator) -> nvarchar|Joins the values of a group.
        #Conditional
        COALESCE(value, ...) -> ANY|Returns the first value that is not null.
        ISNULL(value, other) -> ANY|Returns the second value when the first one is null.
        IIF(condition, then, else) -> ANY|Returns one of two values.
        NULLIF(value, other) -> ANY|Returns null when both values are equal.
        TRY_CAST(value AS type) -> ANY|Converts a value, or returns null when that fails.
        TRY_CONVERT(type, value, style) -> ANY|Converts a value, or returns null when that fails.
        #Text
        CONCAT(value, ...) -> nvarchar|Joins values as text and ignores nulls.
        CONCAT_WS(separator, value, ...) -> nvarchar|Joins values with a separator and ignores nulls.
        LEN(text) -> int|Counts the characters of a text without blanks at its end.
        LOWER(text) -> nvarchar|Converts a text to small letters.
        UPPER(text) -> nvarchar|Converts a text to capital letters.
        TRIM(text) -> nvarchar|Removes blanks at both ends.
        SUBSTRING(text, start, length) -> nvarchar|Returns a part of a text. The first character is 1.
        LEFT(text, length) -> nvarchar|Returns the start of a text.
        RIGHT(text, length) -> nvarchar|Returns the end of a text.
        CHARINDEX(search, text, start) -> int|Returns the place of a text in another one.
        REPLACE(text, from, to) -> nvarchar|Replaces every occurrence of a text.
        FORMAT(value, format, culture) -> nvarchar|Writes a number or date with a format.
        STRING_SPLIT(text, separator) -> TABLE|Returns a row for each part of a divided text.
        #Number
        ABS(number) -> ANY|Returns a number without its sign.
        ROUND(number, digits) -> ANY|Rounds a number to the given digits after the decimal point.
        FLOOR(number) -> ANY|Rounds a number down.
        CEILING(number) -> ANY|Rounds a number up.
        POWER(number, exponent) -> ANY|Raises a number to a power.
        RAND(seed) -> float|Returns a random number from 0 to 1.
        #Date and time
        GETDATE() -> datetime|Returns the present date and time.
        SYSDATETIME() -> datetime2|Returns the present date and time with a high precision.
        DATEADD(part, number, date) -> ANY|Adds a number of parts to a date.
        DATEDIFF(part, start, end) -> int|Counts the borders of a part between two dates.
        DATEPART(part, date) -> int|Returns a part of a date.
        DATEFROMPARTS(year, month, day) -> date|Creates a date.
        EOMONTH(date, months) -> date|Returns the last day of a month.
        YEAR(date) -> int|Returns the year of a date.
        MONTH(date) -> int|Returns the month of a date.
        DAY(date) -> int|Returns the day of a date.
        #JSON
        JSON_VALUE(json, path) -> nvarchar|Returns a value of a JSON text.
        JSON_QUERY(json, path) -> nvarchar|Returns an object or array of a JSON text.
        OPENJSON(json, path) -> TABLE|Returns a row for each member of a JSON text.
        #Window
        ROW_NUMBER() -> bigint|Numbers the rows of a window from 1.
        RANK() -> bigint|Ranks rows with gaps after equal values.
        LAG(value, offset, default) -> ANY|Returns a value from an earlier row of the window.
        LEAD(value, offset, default) -> ANY|Returns a value from a later row of the window.
        #Session
        DB_NAME() -> nvarchar|Returns the name of the selected database.
        SCOPE_IDENTITY() -> numeric|Returns the number that was created last for a new row.
        NEWID() -> uniqueidentifier|Creates a random identifier.
        """;
}
