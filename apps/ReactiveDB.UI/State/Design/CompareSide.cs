// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>One of the two structures that are compared.</summary>
/// <param name="Session">Source.</param>
/// <param name="Scope">Table, schema or database, or null for everything in the source.</param>
internal sealed record CompareSide(IDataSession Session, CatalogItem? Scope)
{
    /// <summary>Gets the shown name of the source.</summary>
    internal string Name { get; init; } = Session.Name;

    /// <summary>Gets the name that is shown.</summary>
    internal string Title => Scope is null || Scope.Name == Session.Name ? Name : $"{Scope.Name} in {Name}";

    /// <summary>Gets a value indicating whether one table is compared.</summary>
    internal bool IsTable => Scope is { IsRelation: true };

    /// <summary>Gets a value indicating whether it can have several schemas.</summary>
    internal bool HasSchemas => Scope is null or { Kind: CatalogKind.Database } && (Session.Dialect.Features & DialectFeatures.Schemas) != 0;

    /// <summary>Gets the reason why the structure cannot be changed, or null.</summary>
    internal string? Reason => DesignAccess.Reason(Session, Scope);

    /// <summary>Selects what is compared. A whole MySQL source means its connected database, because the others on the server do not belong to it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="scope">Table, schema or database, or null for the whole source.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The structure.</returns>
    internal static async Task<CompareSide> CreateAsync(IDataSession session, CatalogItem? scope, CancellationToken cancellationToken) =>
        scope is null && session.Dialect == SqlDialects.MySql && await DesignPlace.CurrentAsync(session, cancellationToken).ConfigureAwait(false) is { } name
            ? new(session, new(CatalogKind.Schema, name, name))
            : new(session, scope);

    /// <summary>Lists the shown names of sources. Sources with the same name also show their product, or their place when that is the same too.</summary>
    /// <param name="sources">Sources.</param>
    /// <returns>The names in the same order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string[] Names(IReadOnlyList<IDataSession> sources) => SqlList.Map(sources, source =>
    {
        var detail = string.Empty;
        foreach (var other in sources)
        {
            if (ReferenceEquals(source, other) || source.Name != other.Name)
            {
                continue;
            }

            if (source.Adapter == other.Adapter)
            {
                detail = source.Location;
            }
            else if (detail.Length == 0)
            {
                detail = source.Adapter;
            }
        }

        return detail.Length == 0 ? source.Name : $"{source.Name} ({detail})";
    });

    /// <summary>Finds the schema whose tables match those of the main schema of another source.</summary>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The schema, or null when the source has none.</returns>
    internal async Task<string?> HomeAsync(CancellationToken cancellationToken) => Scope switch
    {
        { Kind: CatalogKind.Schema } => Scope.Name,
        { IsRelation: true } => Scope.Schema,
        _ => (await DesignPlace.ReadAsync(Session, Scope, cancellationToken).ConfigureAwait(false)).Schema,
    };

    /// <summary>Reads the definitions of the tables and views.</summary>
    /// <param name="progress">Receives the number of tables.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The definitions.</returns>
    internal async Task<IReadOnlyList<TableModel>> ReadAsync(IProgress<WorkProgress>? progress, CancellationToken cancellationToken)
    {
        if (IsTable)
        {
            return [await Session.DescribeAsync(Scope!, cancellationToken).ConfigureAwait(false)];
        }

        var count = progress is null ? null : new Progress<long>(tables => progress.Report(new($"Reading {Counts.Of(tables, "table")} of {Title}", null)));
        return await Session.Catalog!.DatabaseModelAsync(Scope, count, cancellationToken).ConfigureAwait(false);
    }
}
