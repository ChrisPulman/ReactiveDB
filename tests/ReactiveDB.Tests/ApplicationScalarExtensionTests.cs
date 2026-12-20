// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises statically registered application scalars through SQL.</summary>
public sealed class ApplicationScalarExtensionTests
{
    /// <summary>Version of test bundles.</summary>
    private const string BundleVersion = "1.0.0";

    /// <summary>Valid application export.</summary>
    private const string ValidFunction = "app_ok";

    /// <summary>Unactivated function probe.</summary>
    private const string ProbeSql = "SELECT app_twice(2)";

    /// <summary>Checks independent activation, composition and execution across mutations.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ActivationAndSql()
    {
        const int doubled = 4;
        const int pendingAnswer = 6;
        const int stored = 8;
        var calls = 0;
        var function = ApplicationScalarFunction.Create<int, int>("APP_twice", value =>
        {
            calls++;
            return value + value;
        });
        ApplicationScalarFunction[] functions = [function];
        var extension = new ApplicationScalarExtension("business", BundleVersion, functions);
        functions[0] = ApplicationScalarFunction.Create<int, int>("app_other", static value => value);
        var database = new Database([extension, new("extra", BundleVersion, [ApplicationScalarFunction.Create<string, string>("app_echo", static value => value)])]);
        var isolated = new Database([extension]);
        await Assert.That(function.Name).IsEqualTo("APP_twice");
        await Assert.That(async () => await database.Current.QuerySql(ProbeSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        _ = await database.ExecuteSqlAsync("INSTALL business", CancellationToken.None);
        await Assert.That(async () => await database.Current.QuerySql(ProbeSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var catalog = await database.Current.QuerySql("SELECT installed, loaded FROM information_schema.extensions WHERE extension_name = 'business'", CancellationToken.None).SingleAsync();
        await Assert.That((bool)catalog["installed"]!).IsTrue();
        await Assert.That((bool)catalog["loaded"]!).IsFalse();
        _ = await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        var pending = database.Current.QuerySql("SELECT app_twice(3) AS answer", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("LOAD extra", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("LOAD business", CancellationToken.None);
        var row = await database.Current.QuerySql("SELECT app_twice(2) AS n, app_echo('hello') AS text, ST_X(ST_Point(1,2)) AS x, app_twice(NULL) AS missing", CancellationToken.None).SingleAsync();
        await Assert.That(row["n"]).IsEqualTo(doubled);
        await Assert.That(row["text"]).IsEqualTo("hello");
        await Assert.That(row["x"]).IsEqualTo(1D);
        await Assert.That(row["missing"]).IsNull();
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That((await pending.SingleAsync())["answer"]).IsEqualTo(pendingAnswer);
        await Assert.That(async () => await isolated.Current.QuerySql(ProbeSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql(ProbeSql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_twice(1,2)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await database.Current.QuerySql("SELECT app_twice('wrong')", CancellationToken.None).ToArrayAsync()).Throws<ArgumentException>();
        _ = await database.ExecuteSqlAsync("CREATE TABLE values_table (n INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO values_table SELECT app_twice(4)", CancellationToken.None);
        await Assert.That((await database.Current.QuerySql("SELECT n FROM values_table WHERE app_twice(n) = 16", CancellationToken.None).SingleAsync())["n"]).IsEqualTo(stored);
    }

    /// <summary>Checks validation and reserved namespaces before any SQL callback runs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RegistrationValidation()
    {
        foreach (var name in new[] { string.Empty, " ", "upper", "ST_Point", "app_", "app_bad-name", "app_é" })
        {
            await Assert.That(() => ApplicationScalarFunction.Create<int, int>(name, static value => value)).Throws<ArgumentException>();
        }

        await Assert.That(static () => ApplicationScalarFunction.Create<int, int>(null!, static value => value)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int>(ValidFunction, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<object, int>(ValidFunction, static _ => 1)).Throws<ArgumentException>();
        await Assert.That(static () => ApplicationScalarFunction.Create<int, int?>(ValidFunction, static value => value)).Throws<ArgumentException>();
        await Assert.That(static () => new ApplicationScalarExtension("bad", BundleVersion, null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new ApplicationScalarExtension("bad", BundleVersion, [null!])).Throws<ArgumentNullException>();
        var function = ApplicationScalarFunction.Create<int, int>(ValidFunction, static value => value);
        await Assert.That(() => new ApplicationScalarExtension("bad", BundleVersion, [function, function])).Throws<ArgumentException>();
        await Assert.That(() => new ApplicationScalarExtension("Invalid", BundleVersion, [function])).Throws<ArgumentException>();
        await Assert.That(() => new ApplicationScalarExtension("valid", "invalid", [function])).Throws<ArgumentException>();
        var extension = new ApplicationScalarExtension("valid", BundleVersion, [function]);
        await Assert.That(static () => new Database(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => new Database([null!])).Throws<ArgumentNullException>();
        await Assert.That(() => new Database([extension, extension])).Throws<InvalidOperationException>();
        await Assert.That(static () => new Database([new("spatial", BundleVersion, [])])).Throws<InvalidOperationException>();
        var conflicting = ApplicationScalarFunction.Create<int, int>("APP_OK", static value => value);
        await Assert.That(() => new Database([extension, new("other", BundleVersion, [conflicting])])).Throws<InvalidOperationException>();
    }

    /// <summary>Checks portable exact scalar types, nulls and sanitized callback failures.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ScalarTypesAndFailures()
    {
        var database = new Database([new("types", BundleVersion, [
            ApplicationScalarFunction.Create<long, long>("app_long", static value => value),
            ApplicationScalarFunction.Create<double, double>("app_double", static value => value),
            ApplicationScalarFunction.Create<decimal, decimal>("app_decimal", static value => value),
            ApplicationScalarFunction.Create<bool, bool>("app_bool", static value => value),
            ApplicationScalarFunction.Create<string, string>("app_null", static _ => null!),
            ApplicationScalarFunction.Create<int, int>("app_error", static _ => throw new InvalidOperationException("private callback details")),
        ])]);
        _ = await database.ExecuteSqlAsync("LOAD types", CancellationToken.None);
        const int sample = 2;
        const string query = "SELECT app_long(CAST(2 AS BIGINT)) AS a, app_double(CAST(2 AS DOUBLE)) AS b, "
            + "app_decimal(CAST(2 AS DECIMAL)) AS c, app_bool(TRUE) AS d, app_null('value') AS e";
        var row = await database.Current.QuerySql(query, CancellationToken.None).SingleAsync();
        await Assert.That(row["a"]).IsEqualTo((long)sample);
        await Assert.That(row["b"]).IsEqualTo((double)sample);
        await Assert.That(row["c"]).IsEqualTo((decimal)sample);
        await Assert.That((bool)row["d"]!).IsTrue();
        await Assert.That(row["e"]).IsNull();
        await Assert.That(async () => await database.Current.QuerySql("SELECT ST_Point(1,2)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        var error = await Assert.That(async () => await database.Current.QuerySql("SELECT app_error(1)", CancellationToken.None).ToArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).IsEqualTo("Scalar function execution failed.");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () => await database.ExecuteSqlAsync("LOAD spatial", canceled.Token)).Throws<OperationCanceledException>();
        await database.Current.Extensions!.Dispatcher.DisposeAsync();
        await Assert.That(database.Current.Extensions.CaptureStatement().Bindings).IsNull();
    }

    /// <summary>Checks every service merge ordering without depending on dictionary iteration order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ServiceComposition()
    {
        var application = new SqlStatementBindings(false, System.Collections.Immutable.ImmutableDictionary<string, BoundScalarFunction>.Empty);
        var spatial = new SqlStatementBindings();
        await Assert.That(SqlStatementBindings.Combine([])).IsNull();
        foreach (var services in new[] { new[] { spatial, application }, [application, spatial], [application, application], [spatial, spatial] })
        {
            await Assert.That(SqlStatementBindings.Combine(services)).IsNotNull();
        }
    }
}
