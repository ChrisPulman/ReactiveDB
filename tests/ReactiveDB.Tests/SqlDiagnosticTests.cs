// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks original SQL locations and recovery through public statement boundaries.</summary>
public sealed class SqlDiagnosticTests
{
    /// <summary>Canary query after failure.</summary>
    private const string Probe = "SELECT 1";

    /// <summary>Line following a single newline.</summary>
    private const int SecondLine = 2;

    /// <summary>Ordinal after BEGIN and CREATE.</summary>
    private const int ThirdStatement = 3;

    /// <summary>SQLFRONT-05 accepts digit separators independently of the process culture.</summary>
    /// <param name="culture">Culture to install for this flow.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("en-US")]
    [Arguments("fr-FR")]
    public async Task DigitSeparatorsRespectCulture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            var snapshot = new Database().Current;
            await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, "SELECT 1_000 + 2 AS x")).IsEqualTo("1002");
            var error = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, "SELECT 1__000")).Throws<FormatException>();
            var diagnostic = SqlDiagnostic.Get(error!)!;
            await Assert.That(diagnostic.Start).IsEqualTo("SELECT ".Length);
            await Assert.That(diagnostic.Length).IsEqualTo("1__000".Length);
            await Assert.That(diagnostic.Category).IsEqualTo(SqlDiagnosticCategory.Lexical);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>SQLFRONT-15 retains original UTF-16 offsets through literal and comment normalization.</summary>
    /// <param name="newline">Source line ending.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\r\n")]
    [Arguments("\n")]
    [Arguments("\r")]
    public async Task SyntaxSpanUsesOriginalText(string newline)
    {
        const string line = "  '😀', 1_000 + ";
        var prefix = $"SELECT /*😀*/ $$abc$$,{newline}{line}";
        var snapshot = new Database().Current;
        var error = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, $"{prefix})")).Throws<FormatException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Code).IsEqualTo("SQL_SYNTAX");
        await Assert.That(diagnostic.Start).IsEqualTo(prefix.Length);
        await Assert.That(diagnostic.Length).IsEqualTo(1);
        await Assert.That(diagnostic.Line).IsEqualTo(SecondLine);
        await Assert.That(diagnostic.Column).IsEqualTo(line.Length + 1);
        await Assert.That(diagnostic.StatementOrdinal).IsEqualTo(1);
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, Probe)).IsEqualTo("1");
    }

    /// <summary>SQLFRONT-16 rejects each exhausted scanner budget before binding and permits a subsequent query.</summary>
    /// <param name="code">Expected budget identifier.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SQL_LIMIT_TOKENS")]
    [Arguments("SQL_LIMIT_NESTING")]
    [Arguments("SQL_LIMIT_LITERAL")]
    [Arguments("SQL_LIMIT_PARAMETERS")]
    public async Task LimitKeepsSessionUsable(string code)
    {
        var snapshot = new Database().Current;
        var expression = code switch
        {
            "SQL_LIMIT_TOKENS" => new string(',', SqlComments.MaximumTokens),
            "SQL_LIMIT_NESTING" => new string('(', SqlComments.MaximumDepth + 1),
            "SQL_LIMIT_LITERAL" => $"'{new string('x', SqlComments.MaximumLiteral)}'",
            _ => string.Join(',', Enumerable.Repeat("?", SqlComments.MaximumParameters + 1)),
        };
        var sql = $"SELECT {expression}";
        var error = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, sql)).Throws<FormatException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Code).IsEqualTo(code);
        await Assert.That(diagnostic.Category).IsEqualTo(SqlDiagnosticCategory.ResourceLimit);
        await Assert.That(diagnostic.Start + diagnostic.Length).IsEqualTo(sql.Length);
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, Probe)).IsEqualTo("1");
        await Assert.That(() => SqlParameters.Prepare(sql)).Throws<FormatException>();
    }

    /// <summary>Script diagnostics count only nonempty statements, including transaction control.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BatchCountsNonemptyStatements()
    {
        const string prefix = ";BEGIN; ; /* ; */ CREATE TABLE sample (n INTEGER); \r\n INSERT INTO sample VALUES (";
        var database = new Database();
        var error = await Assert.That(async () => await database.ExecuteBatchAsync($"{prefix}1__2); COMMIT", CancellationToken.None)).Throws<FormatException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.StatementOrdinal).IsEqualTo(ThirdStatement);
        await Assert.That(diagnostic.Start).IsEqualTo(prefix.Length);
        var failure = await Assert.That(async () => await database.ExecuteBatchAsync($"{prefix}1 + ); COMMIT", CancellationToken.None)).Throws<FormatException>();
        var syntax = SqlDiagnostic.Get(failure!)!;
        await Assert.That(syntax.StatementOrdinal).IsEqualTo(ThirdStatement);
        await Assert.That(syntax.Line).IsEqualTo(SecondLine);
        await Assert.That(syntax.Start).IsEqualTo(prefix.Length + "1 + ".Length);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, Probe)).IsEqualTo("1");
    }

    /// <summary>Bound values stay out of diagnostic messages.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BindingRedactsValues()
    {
        const string secret = "private value";
        var template = SqlParameters.Prepare("SELECT $name, missing FROM absent");
        var binding = template.BindNamed(new Dictionary<string, object?> { ["name"] = secret });
        var error = await Assert.That(async () => await binding.Query(new Database().Current).ToArrayAsync()).Throws<KeyNotFoundException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Category).IsEqualTo(SqlDiagnosticCategory.Catalog);
        await Assert.That(diagnostic.Message).DoesNotContain(secret);
        await Assert.That(SqlDiagnostic.Get(new FormatException())).IsNull();
    }

    /// <summary>Long flat expressions retain the parser's separate term budgets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParserBudgetsRemainIndependent()
    {
        const int excessive = 300;
        var terms = string.Join('+', Enumerable.Repeat("1", excessive));
        var conditions = string.Join(" AND ", Enumerable.Repeat("1=1", excessive));
        var snapshot = new Database().Current;
        var scalar = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, $"SELECT {terms}")).Throws<FormatException>();
        var predicate = await Assert.That(async () => await SqlCriterionRows.ReadAsync(snapshot, $"SELECT * FROM range(1) WHERE {conditions}")).Throws<FormatException>();
        await Assert.That(SqlDiagnostic.Get(scalar!)!.Category).IsEqualTo(SqlDiagnosticCategory.ResourceLimit);
        await Assert.That(SqlDiagnostic.Get(predicate!)!.Category).IsEqualTo(SqlDiagnosticCategory.ResourceLimit);
        await Assert.That(await SqlCriterionRows.ReadAsync(snapshot, Probe)).IsEqualTo("1");
    }

    /// <summary>Returning writes on a file validate the source before mutation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReturningPreservesSource()
    {
        using var root = new TransferRoot();
        var token = CancellationToken.None;
        await using var file = await DatabaseFile.OpenAsync(root.Combine("diagnostics.dbrx"), new(), token);
        _ = await file.ExecuteSqlAsync("CREATE TABLE numbers (n INTEGER PRIMARY KEY)", token);
        const string invalid = "INSERT INTO numbers VALUES (1__0) RETURNING n";
        var error = await Assert.That(async () => await file.ExecuteReturningAsync(invalid, token)).Throws<FormatException>();
        await Assert.That(SqlDiagnostic.Get(error!)!.Code).IsEqualTo("SQL_LEX_NUMBER");
        var rows = await file.ExecuteReturningAsync("INSERT INTO numbers VALUES (1_0) RETURNING n", token);
        const int ten = 10;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["n"]).IsEqualTo(ten);
    }

    /// <summary>Only literal tokens consume the literal budget, including escape and dollar strings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExtendedStringsRespectLiteralBudget()
    {
        var body = new string('a', SqlComments.MaximumLiteral);
        foreach (var literal in new[] { $"E'{body}'", $"$tag${body}$tag$", $"1{new string('0', SqlComments.MaximumLiteral)}" })
        {
            var error = await Assert.That(() => SqlParameters.Prepare($"SELECT {literal}")).Throws<FormatException>();
            await Assert.That(SqlDiagnostic.Get(error!)!.Code).IsEqualTo("SQL_LIMIT_LITERAL");
        }

        await Assert.That(SqlParameters.Prepare($"SELECT a{body}")).IsNotNull();
        await Assert.That(await SqlCriterionRows.ReadAsync(new Database().Current, "SELECT E'1_2'")).IsEqualTo("1_2");
    }

    /// <summary>Prepared syntax errors refer to the template before rewriting comments and placeholders.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedSyntaxKeepsOriginalOffset()
    {
        const string prefix = "SELECT /* 😀 */ $parameter + ";
        var template = SqlParameters.Prepare($"{prefix})");
        var binding = template.BindNamed(new Dictionary<string, object?> { ["parameter"] = 1 });
        var error = await Assert.That(async () => await binding.Query(new Database().Current).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(SqlDiagnostic.Get(error!)!.Start).IsEqualTo(prefix.Length);
    }

    /// <summary>Opening and advancing a row stream both preserve provider errors.</summary>
    /// <param name="open">Whether opening the cursor fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task DeferredProviderError(bool open)
    {
        var rows = new SqlDiagnosticRows(Probe, new BrokenRows(open));
        var error = await Assert.That(async () => await rows.ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(SqlDiagnostic.Get(error!)!.Category).IsEqualTo(SqlDiagnosticCategory.Execution);
    }

    /// <summary>A failed prepared write preserves the exception and the session's prepared handle.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedConstraintFailureIsRecoverable()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE checks (id INT PRIMARY KEY, amount INT CHECK (amount > 0))", token);
        _ = await db.ExecuteSqlAsync("PREPARE add_item AS INSERT INTO checks VALUES (1, ?)", token);
        var error = await Assert.That(async () => await db.ExecuteSqlAsync("EXECUTE add_item(-12345)", token)).Throws<InvalidOperationException>();
        var diagnostic = SqlDiagnostic.Get(error!)!;
        await Assert.That(diagnostic.Category).IsEqualTo(SqlDiagnosticCategory.Constraint);
        await Assert.That(diagnostic.Message).DoesNotContain("12345");
        await Assert.That(await db.ExecuteSqlAsync("EXECUTE add_item(1)", token)).IsEqualTo(1L);
    }

    /// <summary>Provider failing before its first row.</summary>
    /// <param name="open">Whether opening the cursor fails.</param>
    private sealed class BrokenRows(bool open) : IAsyncEnumerable<IReadOnlyDictionary<string, object?>>, IAsyncEnumerator<IReadOnlyDictionary<string, object?>>
    {
        /// <inheritdoc/>
        public IReadOnlyDictionary<string, object?> Current => throw new InvalidOperationException();

        /// <inheritdoc/>
        public IAsyncEnumerator<IReadOnlyDictionary<string, object?>> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            open ? throw new InvalidOperationException() : this;

        /// <inheritdoc/>
        public ValueTask<bool> MoveNextAsync() => throw new InvalidOperationException();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public ValueTask DisposeAsync() => default;
    }
}
