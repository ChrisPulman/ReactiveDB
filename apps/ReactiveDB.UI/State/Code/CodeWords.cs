// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Keywords and data types of a language, for colors and completion.</summary>
internal sealed class CodeWords
{
    /// <summary>Keywords that every SQL language understands.</summary>
    private const string Common =
        """
        ADD ALL ALTER ANALYZE AND ANY AS ASC BEGIN BETWEEN BY CASCADE CASE CAST CHECK COLLATE COLUMN COMMIT CONSTRAINT CREATE CROSS CURRENT CURRENT_DATE CURRENT_TIME
        CURRENT_TIMESTAMP DATABASE DEFAULT DELETE DESC DISTINCT DROP ELSE END ESCAPE EXCEPT EXISTS EXPLAIN FALSE FOLLOWING FOR FOREIGN FROM FULL FUNCTION GROUP HAVING IF IN INDEX
        INNER INSERT INTERSECT INTO IS JOIN KEY LEFT LIKE LIMIT NATURAL NOT NULL OF OFFSET ON OR ORDER OUTER OVER PARTITION PRECEDING PRIMARY PROCEDURE RANGE REFERENCES RENAME
        RESTRICT RIGHT ROLLBACK ROW ROWS SAVEPOINT SELECT SET TABLE TEMPORARY THEN TO TRANSACTION TRIGGER TRUE TRUNCATE UNBOUNDED UNION UNIQUE UPDATE USING VALUES VIEW WHEN WHERE
        WINDOW WITH
        """;

    /// <summary>More keywords of ReactiveDB.</summary>
    private const string NativeKeywords =
        """
        ABORT ANTI ASOF ATTACH AUTHORIZATION CHECKPOINT COLUMNS COMMENT CONFLICT COPY CUBE DEALLOCATE DESCRIBE DETACH DO ENUM EXCLUDE EXECUTE EXPORT FILTER FIRST FORCE FORMAT
        GENERATED GROUPING GROUPS HEADER IGNORE ILIKE IMPORT INCREMENT INSTALL ISNULL LAST LATERAL LOAD MACRO MATCHED MATERIALIZED MERGE NEXT NOTHING NOTNULL NULLS
        PIVOT POSITIONAL PRAGMA PREPARE QUALIFY RECURSIVE RELEASE REPLACE RESET RETURNING ROLLUP SAMPLE SCHEMA SEARCH_PATH SEMI SEQUENCE SETS SHOW SIMILAR START STORED SUMMARIZE
        TABLESAMPLE TEMP TIES TRY_CAST TYPE UNPIVOT USE VACUUM VIRTUAL WITHIN
        """;

    /// <summary>More keywords of SQLite.</summary>
    private const string SqliteKeywords =
        """
        ABORT ACTION AFTER ALWAYS ATTACH AUTOINCREMENT BEFORE CONFLICT DEFERRABLE DEFERRED DETACH DO EACH EXCLUDE EXCLUSIVE FAIL FILTER FIRST GENERATED GLOB GROUPS IGNORE
        IMMEDIATE INDEXED INITIALLY INSTEAD ISNULL LAST MATCH MATERIALIZED NO NOTHING NOTNULL NULLS OTHERS PLAN PRAGMA QUERY RAISE RECURSIVE REGEXP REINDEX RELEASE REPLACE
        RETURNING ROWID STORED STRICT TEMP TIES VACUUM VIRTUAL WITHOUT
        """;

    /// <summary>More keywords of PostgreSQL.</summary>
    private const string PostgreSqlKeywords =
        """
        ABORT AFTER ALWAYS ARRAY ATOMIC AUTHORIZATION BEFORE CALL CHECKPOINT CLUSTER COMMENT CONCURRENTLY CONFLICT COPY CUBE CURRENT_ROLE CURRENT_USER CURSOR DATA DEALLOCATE
        DECLARE DEFERRABLE DEFERRED DISABLE DO DOMAIN EACH ENABLE ENUM EXCLUDE EXECUTE EXTENSION FETCH FILTER FIRST FORCE FREEZE GENERATED GRANT GROUPING GROUPS IDENTITY ILIKE
        IMMEDIATE IMMUTABLE INCLUDE INHERITS INITIALLY INSTEAD ISNULL ISOLATION LANGUAGE LAST LATERAL LEVEL LISTEN LOCK LOCKED LOGGED MATCH MATCHED MATERIALIZED MERGE NEXT NO
        NOTHING NOTIFY NOTNULL NOWAIT NULLS ONLY OPERATOR ORDINALITY OTHERS OVERLAPS OWNED OWNER PLPGSQL POLICY PREPARE PRIVILEGES PUBLICATION RECURSIVE REFRESH REINDEX RELEASE
        REPLACE RESET RETURN RETURNING RETURNS REVOKE ROLE ROLLUP SCHEMA SECURITY SEQUENCE SERVER SESSION_USER SETS SHOW SIMILAR SKIP STABLE START STATISTICS STORAGE STORED STRICT
        SUBSCRIPTION SYMMETRIC TABLESAMPLE TABLESPACE TEMP TIES TYPE UNLISTEN UNLOGGED USER VACUUM VERBOSE VOLATILE WITHIN WITHOUT
        """;

    /// <summary>More keywords of MySQL and MariaDB.</summary>
    private const string MySqlKeywords =
        """
        AFTER ALGORITHM AUTO_INCREMENT BEFORE BINARY CALL CHANGE CHARACTER CHARSET CLOSE COLUMNS COMMENT CONDITION CONTINUE CONVERT CURSOR DATABASES DEALLOCATE DECLARE DEFINER
        DELIMITER DESCRIBE DETERMINISTIC DISTINCTROW DIV DO DUAL DUPLICATE EACH ELSEIF ENGINE EVENT EXECUTE EXIT FETCH FIRST FORCE FULLTEXT GENERATED GRANT HANDLER IGNORE INTERVAL
        INVOKER ITERATE KEYS KILL LEAVE LOAD LOCK LOOP MATCH MOD MODIFY NO OPEN OPTIMIZE OUT OUTFILE PREPARE PURGE QUICK READ RECURSIVE REGEXP RELEASE REPAIR REPEAT REPLACE RETURN
        RETURNING RETURNS REVOKE RLIKE SCHEMA SECURITY SEPARATOR SHOW SIGNAL SPATIAL SQL START STORED STRAIGHT_JOIN TABLES TEMP UNLOCK UNTIL USE USER VARIABLES VIRTUAL WHILE WRITE
        XOR
        """;

    /// <summary>More keywords of SQL Server.</summary>
    private const string SqlServerKeywords =
        """
        AFTER APPLY AUTHORIZATION BACKUP BREAK BULK CATCH CHECKPOINT CLOSE CLUSTERED COMPUTE CONTINUE CURSOR DBCC DEALLOCATE DECLARE DENY DISABLE ENABLE EXEC EXECUTE EXIT EXTERNAL
        FETCH FILEGROUP FIRST GO GRANT GROUPING HASH HOLDLOCK IDENTITY IDENTITY_INSERT INCLUDE INSTEAD KILL LOOP MATCHED MAXRECURSION MERGE NEXT NOCOUNT NOLOCK NONCLUSTERED OFF
        ONLY OPEN OPTION OUT OUTPUT PERCENT PERSISTED PIVOT PLAN PRINT PROC RAISERROR READ READONLY RECOMPILE RECONFIGURE RESTORE RETURN RETURNS REVERT REVOKE ROLLUP ROWCOUNT
        ROWGUIDCOL SAVE SCHEMA SCHEMABINDING SEQUENCE SESSION_USER SETS SHUTDOWN SOURCE STATISTICS TABLESAMPLE TARGET THROW TIES TOP TRAN TRY TRY_CAST TYPE UNPIVOT UPDLOCK USE USER
        WAITFOR WHILE WITHIN WITHOUT
        """;

    /// <summary>Types that every SQL language understands.</summary>
    private const string CommonTypes = "BIGINT BINARY BLOB BOOLEAN CHAR DATE DATETIME DECIMAL DOUBLE FLOAT INT INTEGER JSON NUMERIC REAL SMALLINT TEXT TIME TIMESTAMP VARBINARY VARCHAR";

    /// <summary>More types of ReactiveDB.</summary>
    private const string NativeTypes =
        """
        BIT BOOL BYTEA HUGEINT INT1 INT2 INT4 INT8 INTERVAL LIST LONG MAP STRING STRUCT TIMESTAMPTZ TIMESTAMP_MS TIMESTAMP_NS TIMESTAMP_S TIMETZ TINYINT UBIGINT UHUGEINT UINTEGER
        UNION USMALLINT UTINYINT UUID VARIANT
        """;

    /// <summary>More types of PostgreSQL.</summary>
    private const string PostgreSqlTypes =
        """
        BIGSERIAL BIT BOOL BYTEA CIDR CITEXT DATERANGE FLOAT4 FLOAT8 INET INT2 INT4 INT4RANGE INT8 INT8RANGE INTERVAL JSONB LINE MACADDR MONEY NAME NUMRANGE OID POINT POLYGON
        PRECISION REGCLASS SERIAL SMALLSERIAL TIMESTAMPTZ TIMETZ TSQUERY TSRANGE TSTZRANGE TSVECTOR UUID VARYING XML ZONE
        """;

    /// <summary>More types of MySQL and MariaDB.</summary>
    private const string MySqlTypes = "BIT BOOL ENUM GEOMETRY LONGBLOB LONGTEXT MEDIUMBLOB MEDIUMINT MEDIUMTEXT POINT TINYBLOB TINYINT TINYTEXT UNSIGNED YEAR ZEROFILL";

    /// <summary>More types of SQL Server.</summary>
    private const string SqlServerTypes =
        """
        BIT DATETIME2 DATETIMEOFFSET GEOGRAPHY GEOMETRY HIERARCHYID IMAGE MAX MONEY NCHAR NTEXT NVARCHAR ROWVERSION SMALLDATETIME SMALLMONEY SQL_VARIANT SYSNAME TINYINT
        UNIQUEIDENTIFIER XML
        """;

    /// <summary>Lookup of keywords.</summary>
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _keywords;

    /// <summary>Lookup of types.</summary>
    private readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> _types;

    /// <summary>Initializes a new instance of the <see cref="CodeWords"/> class.</summary>
    /// <param name="keywords">Keywords, separated by spaces.</param>
    /// <param name="types">Types, separated by spaces.</param>
    private CodeWords(string keywords, string types)
    {
        Keywords = Divide(keywords);
        Types = Divide(types);
        _keywords = Lookup(Keywords);
        _types = Lookup(Types);
    }

    /// <summary>Gets the keywords in capital letters.</summary>
    internal IReadOnlyList<string> Keywords { get; }

    /// <summary>Gets the types in capital letters.</summary>
    internal IReadOnlyList<string> Types { get; }

    /// <summary>Selects the words of a language.</summary>
    /// <param name="language">Language.</param>
    /// <returns>The words.</returns>
    internal static CodeWords For(CodeLanguage language)
    {
        var (keywords, types) = language switch
        {
            CodeLanguage.Native => (NativeKeywords, NativeTypes),
            CodeLanguage.Sqlite => (SqliteKeywords, string.Empty),
            CodeLanguage.PostgreSql => (PostgreSqlKeywords, PostgreSqlTypes),
            CodeLanguage.MySql => (MySqlKeywords, MySqlTypes),
            CodeLanguage.SqlServer => (SqlServerKeywords, SqlServerTypes),
            _ => (string.Empty, string.Empty),
        };
        return language is CodeLanguage.Plain ? new(keywords, types) : new($"{Common} {keywords}", $"{CommonTypes} {types}");
    }

    /// <summary>Classifies a word.</summary>
    /// <param name="word">Word without quotes.</param>
    /// <returns>Whether it is a keyword, a type or an ordinary name.</returns>
    internal CodeTokenKind Classify(ReadOnlySpan<char> word)
    {
        if (_keywords.Contains(word))
        {
            return CodeTokenKind.Keyword;
        }

        return _types.Contains(word) ? CodeTokenKind.Type : CodeTokenKind.Word;
    }

    /// <summary>Divides a list of words.</summary>
    /// <param name="words">Words, separated by spaces.</param>
    /// <returns>The words in alphabetical order.</returns>
    private static string[] Divide(string words)
    {
        var result = words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Array.Sort(result, StringComparer.Ordinal);
        return result;
    }

    /// <summary>Creates a set that can be searched without allocating.</summary>
    /// <param name="words">Words.</param>
    /// <returns>The lookup.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Lookup(IReadOnlyList<string> words) =>
        new HashSet<string>(words, StringComparer.OrdinalIgnoreCase).GetAlternateLookup<ReadOnlySpan<char>>();
}
