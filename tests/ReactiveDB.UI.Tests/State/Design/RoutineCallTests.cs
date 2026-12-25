// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Tests.State.Design;

/// <summary>Tests the calls of functions and procedures.</summary>
public sealed class RoutineCallTests
{
    /// <summary>Name of the function.</summary>
    private const string Tax = "tax";

    /// <summary>Text type of the servers.</summary>
    private const string Number = "int";

    /// <summary>Verifies that functions and procedures of every engine run with values and default values.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FunctionsRun(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        if (!DesignAccess.Has(session, DialectFeatures.Routines | DialectFeatures.Macros))
        {
            return;
        }

        var function = new CatalogItem(CatalogKind.Routine, Tax, schema);
        var procedure = function with { Name = "show_id", Detail = RoutineText.Procedure, Subtype = RoutineText.Procedure };
        var isNative = session is NativeSession;
        await CreateAsync(isNative
            ? new(function) { Routine = new(RoutineText.Parameters("price DECIMAL, rate := 3, label := 'x'"), "price * rate") }
            : new(function) { Definition = RoutineText.Template(session.Dialect, function, RoutineText.Function) });
        await Assert.That(await RunAsync(function, static parameter => parameter.Name.TrimStart('@') is "price" ? "10" : string.Empty)).StartsWith(isNative ? "30" : "12");
        if (isNative)
        {
            await Assert.That(await RunAsync(function, static parameter => parameter.Name is "label" ? "y" : "2")).StartsWith("4");
            await CreateAsync(new(procedure) { Routine = new([new("start")], "SELECT start + 1 AS id UNION ALL SELECT start + 2", true) });
            await Assert.That(await RunAsync(procedure, static _ => "7")).IsEqualTo("8");
            return;
        }

        await Assert.That(await RunAsync(function, static _ => string.Empty)).IsEmpty();
        await CreateAsync(new(procedure) { Definition = RoutineText.Template(session.Dialect, procedure, RoutineText.Procedure) });

        // A PostgreSQL procedure returns no rows.
        await Assert.That(await RunAsync(procedure, static _ => "7")).IsEqualTo(session.Dialect == SqlDialects.PostgreSql ? string.Empty : "7");

        Task CreateAsync(SchemaObject entry) => DesignRun.RunAsync(session, session.Dialect.Create(entry), null, CancellationToken.None);

        async Task<string> RunAsync(CatalogItem item, Func<ParameterModel, string> values)
        {
            var details = await ObjectDetails.ReadAsync(session, item, CancellationToken.None);
            var rows = await ScriptRows.RunAsync(session, RoutineCall.Write(session.Dialect, details.Routine!, values), CancellationToken.None);
            return rows[0].Rows.Length == 0 ? string.Empty : CellText.Format(rows[0].Rows[0][0]);
        }
    });

    /// <summary>Verifies that MySQL and SQL Server return the values of output parameters through variables.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OutputParametersUseVariables()
    {
        var routine = Routine(new("code", Number, RoutineCall.Input), new("total", Number, RoutineCall.Output));
        await Assert.That(RoutineCall.Write(SqlDialects.MySql, routine, static _ => "5")).IsEqualTo("SET @`total` = '5';\nCALL `shop`.`tax`('5', @`total`);\nSELECT @`total` AS `total`;");
        routine = Routine(new("@code", Number, RoutineCall.Input, "1"), new("@total", Number, RoutineCall.Output));
        await Assert.That(RoutineCall.Write(SqlDialects.SqlServer, routine, static _ => string.Empty))
            .IsEqualTo("DECLARE @total int = NULL;\nEXEC [shop].[tax] @total = @total OUTPUT;\nSELECT @total AS [total];");
        await Assert.That(RoutineCall.CanRun(routine with { Returns = "trigger" })).IsFalse();
    }

    /// <summary>Verifies that a procedure shows the rows that it returns and the values of its output parameters.</summary>
    /// <param name="source">Source name.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [MethodDataSource(typeof(DesignSource), nameof(DesignSource.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsAndOutputValuesAreKept(string source) => DesignSource.OpenAsync(source, static async (session, schema) =>
    {
        const string name = "both";
        var isServer = session.Dialect == SqlDialects.SqlServer;
        if (!isServer && session.Dialect != SqlDialects.MySql)
        {
            return;
        }

        var item = new CatalogItem(CatalogKind.Routine, name, schema, RoutineText.Procedure) { Subtype = RoutineText.Procedure };
        var relation = session.Dialect.Relation(item);
        _ = await session.ExecuteAsync(
            isServer
                ? $"CREATE PROCEDURE {relation} @total int OUTPUT AS BEGIN SELECT 1 AS id UNION ALL SELECT 2; PRINT 'Two rows'; SET @total = 7; END"
                : $"CREATE PROCEDURE {relation} (OUT total int) BEGIN SELECT 1 AS id UNION ALL SELECT 2; SET total = 7; END",
            CancellationToken.None);
        var details = await ObjectDetails.ReadAsync(session, item, CancellationToken.None);
        var results = await ScriptRows.RunAsync(session, RoutineCall.Write(session.Dialect, details.Routine!, static _ => string.Empty), CancellationToken.None);
        await Assert.That(results.Count).IsEqualTo(1 + 1);
        await Assert.That(results[0].Rows.Length).IsEqualTo(1 + 1);
        await Assert.That(CellText.Format(results[1].Rows[0][0])).IsEqualTo("7");
        await Assert.That($"{results[0].Message}{results[1].Message}").IsEqualTo(isServer ? "Two rows" : string.Empty);
    });

    /// <summary>Verifies that only the first rows of a large result are kept.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LargeResultsAreCut() => DesignSource.OpenAsync(DesignSource.Native, static async (session, _) =>
    {
        var rows = (await ScriptRows.RunAsync(session, "SELECT * FROM range(5000)", CancellationToken.None))[0];
        await Assert.That((rows.Rows.Length, rows.IsComplete)).IsEqualTo((ScriptRows.Limit, false));
    });

    /// <summary>Creates a procedure.</summary>
    /// <param name="parameters">Parameters.</param>
    /// <returns>The procedure.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static RoutineDetails Routine(params ParameterModel[] parameters) => new(new(CatalogKind.Routine, Tax, "shop", RoutineText.Procedure), parameters, null, null, null);
}
