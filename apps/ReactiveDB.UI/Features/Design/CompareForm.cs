// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for the structure that another one is compared with.</summary>
internal static class CompareForm
{
    /// <summary>Field with the other source.</summary>
    private const string SourceField = "source";

    /// <summary>Field with the other table or schema.</summary>
    private const string ScopeField = "scope";

    /// <summary>Shows the dialog and opens the comparison.</summary>
    /// <param name="target">Selected table, schema or source.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var (_, side) = await shell.Work.RunAsync($"Reading {session.Name}", token => CompareSide.CreateAsync(session, Subject(target.Item), token));
        if (side is null)
        {
            return;
        }

        IDataSession[] opened = [.. shell.Sources.Items];
        var sources = Array.FindAll(opened, static other => other.Catalog is not null);
        var names = CompareSide.Names(sources);
        var chosen = side with { Name = NameOf(session) };
        var other = Array.Find(sources, source => !ReferenceEquals(source, session)) ?? session;
        FormField[] fields =
        [
            FormField.Choice(SourceField, "Compare with", Array.ConvertAll(sources, source => new FormChoice(NameOf(source), source, source.Adapter))) with { IsRequired = true, Default = other },
            FormField.Choice(ScopeField, chosen.IsTable ? "Table" : "What to compare") with
            {
                IsRequired = true,
                DependsOn = [SourceField],
                Load = (values, token) => LoadAsync(values.Choice<IDataSession>(SourceField), chosen, token),
                Validate = values => IsSame(values, chosen) ? "This would be compared with itself. Choose something else." : null,
            },
        ];
        var hint = sources.Length == 1 ? $" Only {session.Name} is open. To compare it with another database, open that one first." : string.Empty;
        var text = $"The comparison lists what differs. Nothing changes until you review the steps and run them.{hint}";
        var values = await FormDialog.ShowAsync(shell, new($"Compare {chosen.Title}", "Compare", fields) { Text = text });
        if (values?.Choice<IDataSession>(SourceField) is { } source)
        {
            ComparePage.Open(shell, chosen, new(source, Scope(values)) { Name = NameOf(source) });
        }

        string NameOf(IDataSession source) => names[Array.IndexOf(sources, source)];
    }

    /// <summary>Reports whether an entry can be compared.</summary>
    /// <param name="item">Entry, or null for a source.</param>
    /// <returns>Whether it can.</returns>
    internal static bool Accepts(CatalogItem? item) => item is null or { Kind: CatalogKind.Source or CatalogKind.Database or CatalogKind.Schema or CatalogKind.Table };

    /// <summary>Finds what is compared.</summary>
    /// <param name="item">Selected entry, or null.</param>
    /// <returns>Table, schema or database, or null for the whole source.</returns>
    private static CatalogItem? Subject(CatalogItem? item) => item is { Kind: CatalogKind.Source } ? null : item;

    /// <summary>Reads the chosen entry.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>Table, schema or database, or null for the whole source.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CatalogItem? Scope(FormValues values) => Subject(values.Choice<CatalogItem>(ScopeField));

    /// <summary>Reports whether something would be compared with itself.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="chosen">First structure.</param>
    /// <returns>Whether it would.</returns>
    private static bool IsSame(FormValues values, CompareSide chosen) =>
        ReferenceEquals(values[SourceField], chosen.Session)
        && (Scope(values), chosen.Scope) is var (scope, subject)
        && (scope is null ? subject is null : subject is not null && DesignCatalog.IsSame(scope, subject));

    /// <summary>Lists the tables or schemas of a source. The one with the same name comes first.</summary>
    /// <param name="session">Source, or null.</param>
    /// <param name="chosen">First structure.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> LoadAsync(IDataSession? session, CompareSide chosen, CancellationToken cancellationToken)
    {
        if (session is null)
        {
            return [];
        }

        var choices = chosen.IsTable
            ? await TablesAsync(session, chosen, cancellationToken).ConfigureAwait(false)
            : await SchemasAsync(session, cancellationToken).ConfigureAwait(false);
        var match = choices.FindIndex(choice => choice.Value is CatalogItem item && item.Name.Equals(chosen.Scope?.Name, StringComparison.OrdinalIgnoreCase));
        if (match > 0 && !ReferenceEquals(session, chosen.Session))
        {
            var best = choices[match];
            choices.RemoveAt(match);
            choices.Insert(0, best);
        }

        return choices;
    }

    /// <summary>Lists the tables of a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="chosen">First structure, which is a table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The choices.</returns>
    private static async Task<List<FormChoice>> TablesAsync(IDataSession session, CompareSide chosen, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        var near = ReferenceEquals(session, chosen.Session) ? chosen.Scope! : chosen.Scope! with { Database = null };
        foreach (var table in await DesignCatalog.RelationsAsync(session, near, static item => item.Kind is CatalogKind.Table, cancellationToken).ConfigureAwait(false))
        {
            choices.Add(new(PartText.Name(table, chosen.Scope!.Schema), table));
        }

        return choices;
    }

    /// <summary>Lists the whole source and its schemas.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The choices.</returns>
    private static async Task<List<FormChoice>> SchemasAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var whole = await CompareSide.CreateAsync(session, null, cancellationToken).ConfigureAwait(false);
        var kind = session.Dialect == SqlDialects.MySql ? "Database" : "Schema";
        List<FormChoice> choices =
        [
            whole.Scope is { } current ? new($"{kind} {current.Name}", current) : new($"Everything in {session.Name}", new CatalogItem(CatalogKind.Source, session.Name)),
        ];
        foreach (var schema in await DesignCatalog.SchemasAsync(session, null, cancellationToken).ConfigureAwait(false))
        {
            if (schema.Name != whole.Scope?.Name)
            {
                choices.Add(new($"{kind} {schema.Name}", schema));
            }
        }

        return choices;
    }
}
