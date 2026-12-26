// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Checks that a failed registration leaves no function behind.</summary>
public sealed class ExtensionRegistrationRollbackTests
{
    /// <summary>Extension and contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Extension without dependencies.</summary>
    private const string FirstId = "first";

    /// <summary>Extension that fails to register.</summary>
    private const string SecondId = "second";

    /// <summary>Extension that the application registers.</summary>
    private const string Bundle = "bundle";

    /// <summary>Diagnostic for a function outside every active extension.</summary>
    private const string NotBundled = "ExtensionNotBundled*";

    /// <summary>First function in dependency order.</summary>
    private const string First = "app_first";

    /// <summary>Function whose registration can fail.</summary>
    private const string Second = "app_second";

    /// <summary>Function that depends on both others.</summary>
    private const string Third = "app_third";

    /// <summary>Lists the extensions that changed the catalog.</summary>
    private const string Catalog = "SELECT extension_name FROM information_schema.extensions WHERE installed OR loaded ORDER BY extension_name";

    /// <summary>Fails the second of three registrations, checks that nothing is visible, and then loads all three.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task SecondFailureHidesAllThree()
    {
        var acquired = new List<string>();
        var released = new List<string>();
        var names = new Dictionary<SqlStatementBindings, string>(ReferenceEqualityComparer.Instance);
        var fail = true;
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, SqlStatementBindings>(
            new([Describe(FirstId, First), Describe(SecondId, Second, FirstId), Describe("third", Third, SecondId)]),
            Version,
            (entry, _) =>
            {
                if (fail && entry.Id == SecondId)
                {
                    throw new InvalidOperationException("registration");
                }

                var service = entry.Factory(entry);
                names.Add(service, entry.Id);
                acquired.Add(entry.Id);
                return ValueTask.FromResult(service);
            },
            service =>
            {
                released.Add(names[service]);
                return ValueTask.CompletedTask;
            });
        var snapshot = new DatabaseSnapshot(0, ImmutableDictionary<string, ITableState>.Empty) { Extensions = new(dispatcher) };
        await Assert.That(async () => await dispatcher.TryExecuteAsync("LOAD third", CancellationToken.None)).Throws<InvalidOperationException>().WithMessage("registration");
        await Assert.That(string.Join(',', acquired)).IsEqualTo(FirstId);
        await Assert.That(string.Join(',', released)).IsEqualTo(FirstId);
        await Assert.That(dispatcher.Loaded.Count).IsEqualTo(0);
        await Assert.That(dispatcher.Installed.Count).IsEqualTo(0);
        await Assert.That(await VisibleAsync(snapshot)).IsEmpty();
        foreach (var name in new[] { First, Second, Third })
        {
            await RejectsAsync(snapshot, name);
        }

        fail = false;
        _ = await dispatcher.TryExecuteAsync("LOAD third", CancellationToken.None);
        await Assert.That(string.Join(',', await VisibleAsync(snapshot))).IsEqualTo("first,second,third");
        const int expected = 5;
        foreach (var name in new[] { First, Second, Third })
        {
            var row = await snapshot.QuerySql($"SELECT {name}(4) AS v", CancellationToken.None).SingleAsync();
            await Assert.That(row["v"]).IsEqualTo(expected);
        }

        await dispatcher.DisposeAsync();
        await Assert.That(string.Join(',', released)).IsEqualTo($"{FirstId},third,{SecondId},{FirstId}");
    }

    /// <summary>Fails the second function of a scalar, table or aggregate bundle and leaves the open database unchanged.</summary>
    /// <param name="kind">Bundle kind.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("scalar")]
    [Arguments("table")]
    [Arguments("aggregate")]
    public async Task IncompleteBundleRegistersNothing(string kind)
    {
        var database = new Database();
        var reached = 0;
        Action create = kind switch
        {
            "scalar" => () => _ = new ApplicationScalarExtension(Bundle, Version, Fail(Scalar(First), () => reached++)),
            "table" => () => _ = new ApplicationTableExtension(Bundle, Version, Fail(Table(), () => reached++)),
            _ => () => _ = new ApplicationAggregateExtension(Bundle, Version, Fail(Aggregate(), () => reached++)),
        };
        await Assert.That(create).Throws<InvalidOperationException>().WithMessage(SecondId);
        await Assert.That(reached).IsEqualTo(1);
        await Assert.That(await VisibleAsync(database.Current)).IsEmpty();
        await Assert.That(async () => await database.ExecuteSqlAsync("LOAD bundle", CancellationToken.None)).Throws<ArgumentException>().WithMessageMatching(NotBundled);
        await RejectsAsync(database.Current, First);
    }

    /// <summary>Names the missing extension for calls outside the active extensions and keeps other errors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OmittedFunctionsReportTheCapability()
    {
        var database = new Database([new ApplicationScalarExtension(Bundle, Version, [Scalar(First)])]);
        await RejectsAsync(database.Current, First);
        await RejectsAsync(database.Current, "ST_X", "ExtensionNotLoaded*");
        _ = await database.ExecuteSqlAsync("LOAD bundle", CancellationToken.None);
        await RejectsAsync(database.Current, Second);
        await RejectsAsync(database.Current, "ST_X", "ExtensionNotLoaded*");
        await RejectsAsync(database.Current, "missing", "Unknown unary function*");
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM app_rows(4)", CancellationToken.None)).Throws<FormatException>().WithMessageMatching(NotBundled);
        await Assert.That(() => database.Current.QuerySql("SELECT * FROM missing(4)", CancellationToken.None)).Throws<FormatException>().WithMessageMatching("Unsupported table function*");
        _ = await database.ExecuteSqlAsync("LOAD spatial", CancellationToken.None);
        await RejectsAsync(database.Current, "ST_MISSING", "Unknown unary function*");
    }

    /// <summary>Requires a failed call with the expected diagnostic.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <param name="name">Function name.</param>
    /// <param name="message">Message pattern.</param>
    /// <returns>Completion.</returns>
    private static async Task RejectsAsync(DatabaseSnapshot snapshot, string name, string message = NotBundled) =>
        await Assert.That(async () => await snapshot.QuerySql($"SELECT {name}(4) AS v", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessageMatching(message);

    /// <summary>Reads the installed and loaded extension names.</summary>
    /// <param name="snapshot">Database state.</param>
    /// <returns>Extension names.</returns>
    private static async Task<string[]> VisibleAsync(DatabaseSnapshot snapshot)
    {
        var rows = await snapshot.QuerySql(Catalog, CancellationToken.None).ToArrayAsync();
        return Array.ConvertAll(rows, static row => (string)row["extension_name"]!);
    }

    /// <summary>Yields one function and then fails.</summary>
    /// <typeparam name="T">Function type.</typeparam>
    /// <param name="first">Complete function.</param>
    /// <param name="reached">Reports that registration read the first function.</param>
    /// <returns>Incomplete sequence.</returns>
    /// <exception cref="InvalidOperationException">The second function is requested.</exception>
    private static IEnumerable<T> Fail<T>(T first, Action reached)
    {
        yield return first;
        reached();
        throw new InvalidOperationException(SecondId);
    }

    /// <summary>Creates a descriptor with one scalar.</summary>
    /// <param name="id">Extension name.</param>
    /// <param name="function">Function name.</param>
    /// <param name="dependencies">Required extensions.</param>
    /// <returns>Descriptor.</returns>
    private static StaticExtensionDescriptor<object, SqlStatementBindings> Describe(string id, string function, params string[] dependencies)
    {
        var bindings = ImmutableDictionary.Create<string, BoundScalarFunction>(StringComparer.OrdinalIgnoreCase).Add(function, Scalar(function).Binding);
        return new(id, Version, (Version, Version), dependencies, [function], ([], [], []), _ => new(false, bindings));
    }

    /// <summary>Creates a scalar that adds one.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Scalar.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationScalarFunction Scalar(string name) => ApplicationScalarFunction.Create<int, int>(name, static value => value + 1);

    /// <summary>Creates an empty table function.</summary>
    /// <returns>Table function.</returns>
    private static ApplicationTableFunction Table() =>
        new(First, [], [new("n", typeof(int))], static (_, _) => Array.Empty<IReadOnlyList<object?[]>>().ToAsyncEnumerable());

    /// <summary>Creates an aggregate without inputs that matter.</summary>
    /// <returns>Aggregate.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static ApplicationAggregateFunction Aggregate() => ApplicationAggregateFunction.Create(
        First,
        ([typeof(int)], typeof(int)),
        static () => new MemoryStream(),
        static (_, _, _) => { },
        static (_, _, _) => { },
        static (_, _) => 0,
        (ScalarNullHandling.Strict, ScalarVolatility.Volatile));
}
