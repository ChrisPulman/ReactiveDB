// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks immutable aggregate registration and captured catalog metadata.</summary>
public sealed class ApplicationAggregateRegistrationTests
{
    /// <summary>Bundle identifier.</summary>
    private const string Bundle = "totals";

    /// <summary>Case-insensitive name probe.</summary>
    private const string Upper = "APP_TOTAL";

    /// <summary>Registration version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Checks validation and collisions across every application function namespace.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RegistrationRejectsInvalidAndConflictingBundles()
    {
        var function = CreateFunction();
        var extension = new ApplicationAggregateExtension(Bundle, Version, [function]);
        await Assert.That(static () => new ApplicationAggregateExtension(Bundle, Version, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationAggregateExtension(Bundle, Version, [null!])).Throws<ArgumentNullException>();
        await Assert.That(() => new ApplicationAggregateExtension(Bundle, Version, [function, function])).Throws<ArgumentException>();
        await Assert.That(() => new ApplicationAggregateExtension("Invalid", Version, [function])).Throws<ArgumentException>();
        await Assert.That(() => new ApplicationAggregateExtension(Bundle, "invalid", [function])).Throws<ArgumentException>();
        await Assert.That(static () => new Database([], [], null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Database([], [], [null!])).Throws<ArgumentNullException>();
        await Assert.That(() => new Database([], [], [extension, extension])).Throws<InvalidOperationException>();
        var scalar = new ApplicationScalarExtension("scalars", Version, [ApplicationScalarFunction.Create<int, int>(Upper, static value => value)]);
        await Assert.That(() => new Database([scalar], [], [extension])).Throws<InvalidOperationException>();
        var table = new ApplicationTableExtension("tables", Version, [new("app_total", [], [new("n", typeof(int))], static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable())]);
        await Assert.That(() => new Database([], [table], [extension])).Throws<InvalidOperationException>();
    }

    /// <summary>Checks activation, isolation, immutable snapshots and declared function metadata.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CatalogAndStatementCopiesRetainAggregateRegistration()
    {
        ApplicationAggregateFunction[] functions = [CreateFunction()];
        var original = functions[0];
        var extension = new ApplicationAggregateExtension(Bundle, Version, functions);
        functions[0] = null!;
        var database = new Database([], [], [extension]);
        var isolated = new Database([], [], [extension]);
        const string sql = "SELECT function_type, return_type, stability FROM reactivedb_functions() WHERE function_name = 'app_total'";
        await Assert.That((await database.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Length).IsEqualTo(0);
        _ = await database.ExecuteSqlAsync("INSTALL totals", CancellationToken.None);
        await Assert.That(database.Current.Extensions!.CaptureStatement().Bindings).IsNull();
        _ = await database.ExecuteSqlAsync("LOAD totals", CancellationToken.None);
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        var catalog = await database.Current.QuerySql("SELECT function_name FROM reactivedb_functions()", default).ToArrayAsync();
        await Assert.That(Array.Exists(catalog, entry => Equals(entry["function_name"], original.Name))).IsTrue();
        await Assert.That(row["function_type"]).IsEqualTo("aggregate");
        await Assert.That(row["return_type"]).IsEqualTo("INTEGER");
        await Assert.That(row["stability"]).IsEqualTo("VOLATILE");
        await Assert.That(isolated.Current.Extensions!.CaptureStatement().Bindings).IsNull();
        var bindings = database.Current.Extensions.CaptureStatement().Bindings!;
        using var cancellation = new CancellationTokenSource();
        var statement = bindings.ForStatement(cancellation.Token);
        var fullText = SqlStatementBindings.WithFullText(statement, static _ => throw new KeyNotFoundException(), cancellation.Token);
        var merged = SqlStatementBindings.Combine([new SqlStatementBindings(), fullText])!;
        await Assert.That(ReferenceEquals(merged.Aggregates[Upper], original)).IsTrue();
        await Assert.That(merged.HasScalars).IsTrue();
        await Assert.That(merged.For("SELECT app_total(n)")).IsNotNull();
        await Assert.That(merged.CallsAggregate("app_total(n)")).IsTrue();
        await Assert.That(merged.CallsAggregate("'app_total(n)' || \"app_total(n)\"")).IsFalse();
        await Assert.That(merged.ContainsVolatileApplication("APP_TOTAL(n)")).IsTrue();
        var columns = new Dictionary<string, Func<int, object?>>();
        merged.Map(columns);
        await Assert.That(SqlStatementBindings.Volatility(Upper, columns)).IsEqualTo(ScalarVolatility.Volatile);
    }

    /// <summary>Creates an aggregate without invoking any state callback during registration.</summary>
    /// <returns>Registered test function.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationAggregateFunction CreateFunction() => ApplicationAggregateFunction.Create(
        "app_total",
        ([typeof(int)], typeof(int)),
        static () => new State(),
        static (_, _, _) => { },
        static (_, _, _) => { },
        static (_, _) => 0,
        (ScalarNullHandling.Strict, ScalarVolatility.Volatile));

    /// <summary>Minimal owned registration fixture.</summary>
    private sealed class State : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose()
        {
        }
    }
}
