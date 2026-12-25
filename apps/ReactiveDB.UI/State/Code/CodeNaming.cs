// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Writes names in proposals like a person would: with quotes only where the source needs them.</summary>
/// <param name="syntax">Language of the source.</param>
/// <param name="dialect">Writes names with quotes.</param>
internal sealed class CodeNaming(CodeSyntax syntax, ISqlDialect dialect)
{
    /// <summary>Words that a server or SQLite reserves and that are not colored as keywords.</summary>
    private const string OtherReserved =
        """
        ACCESSIBLE ANALYSE ASENSITIVE ASYMMETRIC BOTH BROWSE COALESCE COLLATION CONTAINS CONTAINSTABLE CONVERT CUME_DIST CURRENT_CATALOG CURRENT_ROLE CURRENT_SCHEMA CURRENT_USER DAY_HOUR
        DAY_MICROSECOND DAY_MINUTE DAY_SECOND DEC DELAYED DELETE_DOMAIN_ID DENSE_RANK DISK DISTRIBUTED DO_DOMAIN_IDS DUMP EMPTY ENCLOSED ERRLVL ESCAPED FILE FILLFACTOR FIRST_VALUE
        FLOAT4 FLOAT8 FREETEXT FREETEXTTABLE GENERAL GET GOTO HIGH_PRIORITY HOUR_MICROSECOND HOUR_MINUTE HOUR_SECOND IDENTITYCOL IGNORE_DOMAIN_IDS IGNORE_SERVER_IDS INFILE INOUT
        INSENSITIVE INT1 INT2 INT3 INT4 INT8 IO_AFTER_GTIDS IO_BEFORE_GTIDS JSON_TABLE LAG LAST_VALUE LEAD LEADING LINEAR LINENO LINES LOAD LOCALTIME LOCALTIMESTAMP LONG LOW_PRIORITY
        MANUAL MASTER_BIND MASTER_DEMOTE_TO_REPLICA MASTER_DEMOTE_TO_SLAVE MASTER_HEARTBEAT_PERIOD MASTER_SSL_VERIFY_SERVER_CERT MAXVALUE MIDDLEINT MINUTE_MICROSECOND MINUTE_SECOND
        MODIFIES NATIONAL NOCHECK NO_WRITE_TO_BINLOG NTH_VALUE NTILE NULLIF OFFSETS OPENDATASOURCE OPENQUERY OPENROWSET OPENXML OPTIMIZER_COSTS OPTIONALLY PAGE_CHECKSUM PARALLEL
        PARSE_VCOL_EXPR PERCENT_RANK PLACING PORTION PRECISION PUBLIC RANK READS READTEXT READ_WRITE REF_SYSTEM_ID REPLICATION REQUIRE RESIGNAL ROW_NUMBER RULE SCHEMAS
        SECOND_MICROSECOND SECURITYAUDIT SEMANTICKEYPHRASETABLE SEMANTICSIMILARITYDETAILSTABLE SEMANTICSIMILARITYTABLE SENSITIVE SETUSER SLOW SOME SPECIFIC SQLEXCEPTION SQLSTATE
        SQLWARNING SQL_BIG_RESULT SQL_BUFFER_RESULT SQL_CACHE SQL_CALC_FOUND_ROWS
        SQL_NO_CACHE SQL_SMALL_RESULT SSL STARTING STATS_AUTO_RECALC STATS_PERSISTENT STATS_SAMPLE_PAGES SYSTEM SYSTEM_USER TERMINATED TEXTSIZE TRAILING TRY_CONVERT TSEQUAL UNDO
        UPDATETEXT USAGE UTC_DATE UTC_TIME UTC_TIMESTAMP VALUE VARCHARACTER VARIADIC VARYING WRITETEXT YEAR_MONTH
        """;

    /// <summary>Colored words that are often names and that no source reserves.</summary>
    private const string Ordinary = "NAME DATE DATETIME TIME TIMESTAMP TEXT JSON YEAR TYPE DATA LEVEL COMMENT START FIRST LAST ROLE OWNER LANGUAGE";

    /// <summary>Lookup of <see cref="OtherReserved"/>.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Reserved = NativeWords.Lookup(OtherReserved.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Lookup of <see cref="Ordinary"/>.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Names = NativeWords.Lookup(Ordinary.Split(' '));

    /// <summary>Writes a table or schema.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    internal string Table(string name) => IsBare(name) ? name : Quoted(name);

    /// <summary>Writes a table that is found without its schema. A data file is read with a function.</summary>
    /// <param name="item">Table, view or data file.</param>
    /// <returns>The SQL name.</returns>
    internal string Local(CatalogItem item) => dialect is ReadOnlyDialect ? dialect.Relation(item) : Table(item.Name);

    /// <summary>Writes a column or alias.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    internal string Column(string name) => IsBare(name) ? name : dialect.Column(name);

    /// <summary>Writes a table with the qualification it needs.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>The SQL name.</returns>
    internal string Relation(CatalogItem item)
    {
        if (syntax.Language is CodeLanguage.Native)
        {
            return dialect.Relation(item);
        }

        return string.IsNullOrEmpty(item.Schema) ? Table(item.Name) : $"{Table(item.Schema)}.{Table(item.Name)}";
    }

    /// <summary>Writes a table or schema with quotes, unless ReactiveDB would not accept them.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>The SQL name.</returns>
    private string Quoted(string name)
    {
        if (syntax.Language is not CodeLanguage.Native)
        {
            return dialect.Declared(name);
        }

        // A name that ReactiveDB cannot declare, such as that of a file, can still be read.
        return NativeNames.CanDeclare(name) ? name : dialect.Column(name);
    }

    /// <summary>Reports whether a server or SQLite finds a name that is written without quotes. The dialect of ReactiveDB decides that itself.</summary>
    /// <param name="name">Exact name.</param>
    /// <returns>Whether the quotes can be left out.</returns>
    private bool IsBare(string name)
    {
        // PostgreSQL turns the capital letters of a name without quotes into small ones.
        var isFound = syntax.Language is CodeLanguage.Sqlite or CodeLanguage.MySql or CodeLanguage.SqlServer
            || (syntax.Language is CodeLanguage.PostgreSql && !name.AsSpan().ContainsAnyInRange('A', 'Z'));
        return isFound && SqlName.IsSimple(name) && (Names.Contains(name) || (syntax.Words.Classify(name) is CodeTokenKind.Word && !Reserved.Contains(name)));
    }
}
