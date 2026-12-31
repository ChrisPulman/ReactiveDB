// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks table functions whose schema and estimate depend on their arguments.</summary>
public sealed class ApplicationTableDynamicTests
{
    /// <summary>Function under test.</summary>
    private const string Name = "app_wide";

    /// <summary>First value of each row.</summary>
    private const int FirstValue = 10;

    /// <summary>Argument for which the binder throws.</summary>
    private const int Throwing = -1;

    /// <summary>Argument for which the binder returns nothing.</summary>
    private const int Nothing = -2;

    /// <summary>Rows declared by the binder.</summary>
    private const int Estimate = 7;

    /// <summary>The number of columns follows the argument, also in joins, views and DESCRIBE.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ArgumentsSelectTheSchema()
    {
        var database = await OpenAsync(Function());
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT * FROM app_wide(1)")).IsEqualTo("10");
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT * FROM app_wide(3)")).IsEqualTo("10,11,12");
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT a.c0, b.c1 FROM app_wide(1) AS a JOIN app_wide(2) AS b ON a.c0 = b.c0 WHERE b.c1 = 11")).IsEqualTo("10,11");
        await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, "SELECT c2 FROM app_wide(2)")).Throws<Exception>();
        _ = await database.ExecuteSqlAsync("CREATE VIEW wide AS SELECT c1 FROM app_wide(2)", CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT c1 FROM wide")).IsEqualTo("11");
        await Assert.That(Function().HasDynamicSchema).IsTrue();
        await Assert.That(Function().Columns).IsEmpty();
        await Assert.That(static () => Function().Reader(new([], [], [], null), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>EXPLAIN reports the estimate of the call, or of the registration when the call has none.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExplainShowsTheEstimate()
    {
        const long fallback = 99;
        var database = await OpenAsync(Function(fallback));
        const string filter = "scan_estimated_rows";
        await Assert.That(await PlanAsync("EXPLAIN SELECT * FROM app_wide(1)")).Contains($"{filter}={Estimate}").And.Contains("scan_estimate_source=declared").And.Contains("scan=application table");
        await Assert.That(await PlanAsync("EXPLAIN SELECT * FROM app_wide(2)")).Contains($"{filter}={fallback}");
        var unknown = await OpenAsync(Function());
        database = unknown;
        await Assert.That(await PlanAsync("EXPLAIN SELECT * FROM app_wide(2)")).DoesNotContain(filter);

        async Task<string> PlanAsync(string sql)
        {
            var fields = new List<string>();
            await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
            {
                fields.Add(string.Join('=', row.Values));
            }

            return string.Join(';', fields);
        }
    }

    /// <summary>Rejected arguments keep their message. Other binder failures do not.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BinderFailuresAreSeparated()
    {
        var database = await OpenAsync(Function());
        await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, "SELECT * FROM app_wide(0)")).Throws<FormatException>().WithMessage("columns must be positive");
        foreach (var sql in new[] { "SELECT * FROM app_wide(-1)", "SELECT * FROM app_wide(-2)" })
        {
            var error = await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, sql)).Throws<ExtensionException>();
            await Assert.That(error!.Phase).IsEqualTo(ExtensionPhase.Binding);
            await Assert.That(error.ToString()).DoesNotContain(ExtensionFixture.Secret);
            await Assert.That(SqlDiagnostic.Get(error)!.Category).IsEqualTo(SqlDiagnosticCategory.Binding);
        }

        await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, "SELECT w.c0 FROM (VALUES (1)) AS v(n), LATERAL app_wide(v.n) AS w"))
            .Throws<FormatException>().WithMessageContaining("literal arguments");
        using var source = new CancellationTokenSource();
        var cancelling = new ApplicationTableFunction(Name, [], (_, token) =>
        {
            source.Cancel();
            token.ThrowIfCancellationRequested();
            return null!;
        });
        await Assert.That(() => cancelling.Bind([], source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>A described extension binds dynamic functions under its own name.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ExtensionsOwnDynamicFunctions()
    {
        var extension = new ApplicationExtension("alpha", ExtensionFixture.Version, [Name], static (_, _) => ValueTask.FromResult(new ApplicationExtensionServices { Tables = [Function()] }));
        var database = Database.Create(new ApplicationExtensionManifest().Register(extension));
        _ = await database.ExecuteSqlAsync("LOAD alpha", CancellationToken.None);
        await Assert.That(await ExtensionFixture.TextAsync(database.Current, "SELECT * FROM app_wide(2)")).IsEqualTo("10,11");
        foreach (var argument in new[] { Throwing, Nothing })
        {
            var error = await Assert.That(async () => await ExtensionFixture.TextAsync(database.Current, $"SELECT * FROM app_wide({argument})")).Throws<ExtensionException>();
            await Assert.That(error!.ExtensionName).IsEqualTo("alpha");
        }
    }

    /// <summary>A live table binds its schema when the attachment is declared.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LiveTablesBindOnce()
    {
        var calls = 0;
        var function = new ApplicationTableFunction("app_live", [], (_, _) =>
        {
            calls++;
            return new([new("id", typeof(int))], static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable());
        });
        var live = new SqlLiveDatabase([KeyValuePair.Create("rows", function)]);
        await Assert.That(live.Tables["rows"].Columns.Count).IsEqualTo(1);
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>A binding validates its schema and estimate.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BindingsAreValidated()
    {
        await Assert.That(static () => new ApplicationTableBinding([], static (_, _) => null!)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationTableBinding([new("id", typeof(int))], static (_, _) => null!) { EstimatedRows = -1 }).Throws<ArgumentOutOfRangeException>();
        var binding = new ApplicationTableFunction(Name, [], static (_, _) => new([new("id", typeof(int))], static (_, _) => null!) { EnablePushdown = false }).Bind([], CancellationToken.None);
        await Assert.That(binding.EnablePushdown).IsFalse();
        await Assert.That(binding.HasDynamicSchema).IsFalse();
        var fixedSetting = new ApplicationTableFunction(Name, [], static (_, _) => new([new("id", typeof(int))], static (_, _) => null!)) { EnablePushdown = false };
        await Assert.That(fixedSetting.Bind([], CancellationToken.None).EnablePushdown).IsFalse();
    }

    /// <summary>Creates a function with one column for each requested number.</summary>
    /// <param name="fallback">Estimate of the registration.</param>
    /// <returns>Dynamic function.</returns>
    private static ApplicationTableFunction Function(long? fallback = null) => new(Name, [typeof(int)], static (arguments, _) => (int)arguments[0]! switch
    {
        0 => throw new FormatException("columns must be positive"),
        Throwing => throw new InvalidOperationException(ExtensionFixture.Secret),
        Nothing => null!,
        var count => Describe(count),
    }) { EstimatedRows = fallback };

    /// <summary>Creates the binding of a valid call.</summary>
    /// <param name="count">Column count.</param>
    /// <returns>Binding with one row.</returns>
    private static ApplicationTableBinding Describe(int count)
    {
        var columns = new ApplicationTableColumn[count];
        var row = new object?[count];
        for (var index = 0; index < count; index++)
        {
            columns[index] = new($"c{index}", typeof(int));
            row[index] = FirstValue + index;
        }

        return new(columns, (_, _) => new IReadOnlyList<object?[]>[] { [row] }.ToAsyncEnumerable()) { EstimatedRows = count == 1 ? Estimate : null };
    }

    /// <summary>Opens a database with one loaded function.</summary>
    /// <param name="function">Table function.</param>
    /// <returns>Database.</returns>
    private static async Task<Database> OpenAsync(ApplicationTableFunction function)
    {
        var database = new Database([], [new("tables", ExtensionFixture.Version, [function])]);
        _ = await database.ExecuteSqlAsync("LOAD tables", CancellationToken.None);
        return database;
    }
}
