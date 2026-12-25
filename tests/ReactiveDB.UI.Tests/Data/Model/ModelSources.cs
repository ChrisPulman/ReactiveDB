// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Data.Model;

/// <summary>Sources of every available adapter for tests of the data model.</summary>
public static class ModelSources
{
    /// <summary>The ReactiveDB engine in memory.</summary>
    internal const string Native = "ReactiveDB";

    /// <summary>Two related tables that every source understands.</summary>
    internal const string Parents = """
        CREATE TABLE groups_of_people (id INTEGER NOT NULL PRIMARY KEY, name VARCHAR(40) NOT NULL);
        CREATE TABLE people (id INTEGER NOT NULL PRIMARY KEY, group_id INTEGER, name VARCHAR(40) NOT NULL);
        INSERT INTO groups_of_people VALUES (1, 'first'), (2, 'second');
        INSERT INTO people VALUES (1, 1, 'Ana'), (2, 2, 'Ben');
        """;

    /// <summary>Lists every available adapter.</summary>
    /// <returns>Adapter names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<string> All() => [Native, .. Servers.All()];

    /// <summary>Creates a source, runs a script in it and checks the result.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="script">Script, or an empty string.</param>
    /// <param name="check">Check that receives the source and the schema of the test, or null in a source without schemas.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task RunAsync(string adapter, string script, Func<IDataSession, CatalogItem?, Task> check)
    {
        if (adapter is Native)
        {
            await using var session = CreateNative();
            await FillAsync(session, script);
            await check(session, SchemaOf(null));
            return;
        }

        await using var scope = await Servers.OpenAsync(adapter);
        await FillAsync(scope.Session, ServerSql.For(adapter, script));
        await check(scope.Session, SchemaOf(scope));
    }

    /// <summary>Runs a script in PostgreSQL and checks it with a new connection, because the first one does not know types that were created later.</summary>
    /// <param name="script">Script.</param>
    /// <param name="check">Check that receives the source and the schema of the test. It does not run without a server.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task RunWithTypesAsync(string script, Func<IDataSession, CatalogItem, Task> check)
    {
        await using var scope = await Servers.TryOpenAsync(Servers.PostgreSql);
        if (scope is null)
        {
            return;
        }

        await FillAsync(scope.Session, script);
        await using var session = await scope.AnotherAsync(scope.Details with { Extra = $"{scope.Details.Extra};Application Name=types" });
        await check(session, SchemaOf(scope)!);
    }

    /// <summary>Shows two related tables of a source that only allows reading.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="check">Check that receives the main view and the schema of the test, or null in a source without schemas.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task ShowReadOnlyAsync(string adapter, Func<MainView, CatalogItem?, Task> check)
    {
        await using var scope = await Servers.OpenAsync(adapter);
        await FillAsync(scope.Session, Parents);
        var session = await scope.AnotherAsync(scope.Details with { IsReadOnly = true });
        await Interface.RunAsync(async view =>
        {
            // The application closes the source.
            await view.Shell.Sources.AddAsync(session, null);
            await check(view, SchemaOf(scope));
        });
    }

    /// <summary>Creates a source, runs a script in it and shows it in the application.</summary>
    /// <param name="adapter">Adapter name.</param>
    /// <param name="script">Script, or an empty string.</param>
    /// <param name="check">Check that receives the main view and the schema of the test, or null in a source without schemas.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task ShowAsync(string adapter, string script, Func<MainView, CatalogItem?, Task> check)
    {
        await using var scope = adapter is Native ? null : await Servers.OpenAsync(adapter);
        var session = scope?.Session ?? (IDataSession)CreateNative();
        await FillAsync(session, ServerSql.For(adapter, script));
        await Interface.RunAsync(async view =>
        {
            // The application closes the source.
            await view.Shell.Sources.AddAsync(session, null);
            await check(view, SchemaOf(scope));
        });
    }

    /// <summary>Finds the schema of a test, because other tests use the same server.</summary>
    /// <param name="scope">Relational source, or null for ReactiveDB.</param>
    /// <returns>The schema, or null.</returns>
    private static CatalogItem? SchemaOf(ServerScope? scope) => scope?.Dialect == ProviderDialect.Sqlite ? null : new(CatalogKind.Schema, scope?.Schema ?? "main");

    /// <summary>Creates an empty ReactiveDB database.</summary>
    /// <returns>The session.</returns>
    private static NativeSession CreateNative() => new(NativeStore.CreateMemory(null), "model", "In memory");

    /// <summary>Runs a script.</summary>
    /// <param name="session">Open session.</param>
    /// <param name="script">Script, or an empty string.</param>
    /// <returns>Completion of the script.</returns>
    private static async Task FillAsync(IDataSession session, string script)
    {
        if (script.Length != 0)
        {
            _ = await SessionReader.TextAsync(session, script);
        }
    }
}
