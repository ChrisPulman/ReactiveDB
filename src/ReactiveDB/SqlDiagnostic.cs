// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Redacted SQL failure details. Offsets and lengths count original UTF-16 code units.</summary>
/// <param name="Category">Failure category.</param>
/// <param name="Code">Stable, culture-independent identifier.</param>
/// <param name="Message">Description without bound values or SQL text.</param>
/// <param name="Start">Zero-based offset.</param>
/// <param name="Length">Span length, zero for an insertion point.</param>
/// <param name="Line">One-based line.</param>
/// <param name="Column">One-based UTF-16 column.</param>
/// <param name="StatementOrdinal">One-based nonempty statement number.</param>
/// <param name="Hint">Optional correction.</param>
[System.Diagnostics.DebuggerDisplay("{Code} at {Line},{Column}")]
public sealed record SqlDiagnostic(SqlDiagnosticCategory Category, string Code, string Message, int Start, int Length, int Line, int Column, int StatementOrdinal, string? Hint = null)
{
    /// <summary>Code of extension failures.</summary>
    private const string ExtensionFailure = "SQL_EXTENSION";

    /// <summary>Retrieves SQL details while preserving the original exception contract.</summary>
    /// <param name="exception">Caught exception.</param>
    /// <returns>Attached diagnostic, or null for an unrelated exception.</returns>
    public static SqlDiagnostic? Get(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception.Data[typeof(SqlDiagnostic)] as SqlDiagnostic;
    }

    /// <summary>Records an integrity violation independently of its human-readable message.</summary>
    /// <param name="message">Original error text.</param>
    /// <returns>The existing integrity exception type.</returns>
    internal static InvalidOperationException Constraint(string message) =>
        new(message) { Data = { [nameof(Constraint)] = true } };

    /// <summary>Marks an ambiguous projection for source resolution at the SQL boundary.</summary>
    /// <param name="name">Unqualified name.</param>
    /// <param name="candidates">Qualified alternatives.</param>
    /// <returns>Existing projection error type.</returns>
    internal static ArgumentException Ambiguous(string name, string[] candidates) =>
        new(Ambiguity(name, candidates), "sql") { Data = { [nameof(Ambiguous)] = name } };

    /// <summary>Marks an ambiguous predicate.</summary>
    /// <param name="name">Unqualified name.</param>
    /// <param name="candidates">Qualified alternatives.</param>
    /// <returns>Existing predicate error type.</returns>
    internal static FormatException AmbiguousPredicate(string name, string[] candidates) =>
        new(Ambiguity(name, candidates)) { Data = { [nameof(Ambiguous)] = name } };

    /// <summary>Creates a located scanner failure.</summary>
    /// <param name="sql">Original text.</param>
    /// <param name="start">Token offset.</param>
    /// <param name="length">Token length.</param>
    /// <param name="category">Failure category.</param>
    /// <param name="code">Stable identifier.</param>
    /// <param name="message">Safe description.</param>
    /// <param name="ordinal">Statement number.</param>
    /// <returns>Located failure.</returns>
    internal static FormatException Error(string sql, int start, int length, SqlDiagnosticCategory category, string code, string message, int ordinal = 1) =>
        new(message) { Data = { [typeof(SqlDiagnostic)] = Locate(sql, start, length, ordinal, category, code, message) } };

    /// <summary>Resolves a rewritten statement against the original caller text.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="source">Original SQL.</param>
    /// <param name="ordinal">Statement number.</param>
    internal static void Rebase(Exception error, string source, int ordinal = 1)
    {
        error.Data.Remove(typeof(SqlDiagnostic));
        Attach(error, source, ordinal);
    }

    /// <summary>Enriches failures at a public statement boundary without replacing the exception.</summary>
    /// <param name="error">Original failure.</param>
    /// <param name="sql">Original text.</param>
    /// <param name="ordinal">Nonempty statement number.</param>
    internal static void Attach(Exception error, string? sql, int ordinal = 1)
    {
        if (sql is null || Get(error) is not null)
        {
            return;
        }

        var name = error.Data[nameof(Ambiguous)] as string;
        var (category, code, message) = name is null ? Classify(error) : (SqlDiagnosticCategory.Binding, "SQL_BIND_AMBIGUOUS", error.Message);
        (int start, int length) = (0, sql.Length);
        try
        {
            (start, length) = SqlComments.Location(sql, ordinal, name, category);
        }
        catch (FormatException)
        {
            (category, code, message) = (SqlDiagnosticCategory.Lexical, "SQL_LEX_LITERAL", "Malformed literal or comment.");
        }

        error.Data[typeof(SqlDiagnostic)] = Locate(sql, start, length, ordinal, category, code, message) with { Hint = name is null ? null : "Qualify the column with its source alias." };
    }

    /// <summary>Enriches a failure of prepared text. Offsets that an inner boundary measured in that text are resolved again.</summary>
    /// <param name="error">Original failure.</param>
    /// <param name="sql">Original text.</param>
    /// <param name="prepared">Text passed to the inner boundary.</param>
    internal static void Attach(Exception error, string? sql, string? prepared)
    {
        if (!ReferenceEquals(sql, prepared))
        {
            error.Data.Remove(typeof(SqlDiagnostic));
        }

        Attach(error, sql);
    }

    /// <summary>Formats the available choices.</summary>
    /// <param name="name">Unqualified name.</param>
    /// <param name="candidates">Qualified alternatives.</param>
    /// <returns>Binding message.</returns>
    private static string Ambiguity(string name, string[] candidates) => $"Ambiguous column '{name}'. Candidates: {string.Join(", ", candidates)}.";

    /// <summary>Maps legacy errors to safe, stable descriptions.</summary>
    /// <param name="error">Caught error.</param>
    /// <returns>Category, code and description.</returns>
    private static (SqlDiagnosticCategory Category, string Code, string Message) Classify(Exception error) => error switch
    {
        OperationCanceledException => (SqlDiagnosticCategory.Cancellation, "SQL_CANCELLED", "Statement cancelled."),
        KeyNotFoundException => (SqlDiagnosticCategory.Catalog, "SQL_CATALOG", "Catalog object not found."),
        InvalidCastException or OverflowException => (SqlDiagnosticCategory.Conversion, "SQL_CONVERSION", "Value cannot be converted."),
        ArgumentException => (SqlDiagnosticCategory.Binding, "SQL_BIND", "Invalid SQL binding."),
        ExtensionCodecUnavailableException => (SqlDiagnosticCategory.Execution, "SQL_CODEC", error.Message),
        ExtensionException { Code: ExtensionErrorCode.ResourceLimit } => (SqlDiagnosticCategory.ResourceLimit, ExtensionFailure, error.Message),
        ExtensionException { Code: not ExtensionErrorCode.Unspecified, Phase: ExtensionPhase.Binding } => (SqlDiagnosticCategory.Binding, ExtensionFailure, error.Message),
        ExtensionException { Code: not ExtensionErrorCode.Unspecified } => (SqlDiagnosticCategory.Execution, ExtensionFailure, error.Message),
        InvalidOperationException when error.Data.Contains(nameof(Constraint)) => (SqlDiagnosticCategory.Constraint, "SQL_CONSTRAINT", "Integrity constraint violated."),
        FormatException when error.Data.Contains(nameof(SqlDiagnosticCategory.ResourceLimit)) =>
            (SqlDiagnosticCategory.ResourceLimit, "SQL_LIMIT_TERMS", "Expression has too many terms."),
        FormatException => (SqlDiagnosticCategory.Syntax, "SQL_SYNTAX", "Invalid SQL syntax."),
        _ => (SqlDiagnosticCategory.Execution, "SQL_EXECUTION", "Statement execution failed."),
    };

    /// <summary>Counts original line breaks without retaining the source.</summary>
    /// <param name="sql">Source text.</param>
    /// <param name="start">Offset.</param>
    /// <param name="length">Length.</param>
    /// <param name="ordinal">Statement number.</param>
    /// <param name="category">Category.</param>
    /// <param name="code">Stable code.</param>
    /// <param name="message">Safe message.</param>
    /// <returns>Located diagnostic.</returns>
    private static SqlDiagnostic Locate(string sql, int start, int length, int ordinal, SqlDiagnosticCategory category, string code, string message)
    {
        var line = 1;
        var origin = 0;
        for (var i = 0; i < start; i++)
        {
            if (sql[i] is not ('\r' or '\n'))
            {
                continue;
            }

            if (sql[i] == '\r' && i + 1 < start && sql[i + 1] == '\n')
            {
                i++;
            }

            origin = i + 1;
            line++;
        }

        return new(category, code, message, start, length, line, start - origin + 1, ordinal);
    }
}
