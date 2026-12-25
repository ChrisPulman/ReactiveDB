// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Statements of a design with what a person should know before they run.</summary>
/// <param name="Steps">Ordered steps, empty when nothing differs.</param>
/// <param name="Warning">What may stop working, or an empty text.</param>
/// <param name="Problem">Why the design cannot be stored, or null.</param>
internal sealed record DesignPlan(IReadOnlyList<DesignStep> Steps, string Warning, string? Problem)
{
    /// <summary>Most columns whose dependents are looked up.</summary>
    private const int MostChecked = 20;

    /// <summary>Gets the stored table, with an exact number of rows when data is lost.</summary>
    internal TableModel? Stored { get; private init; }

    /// <summary>Writes the statements of a design.</summary>
    /// <param name="session">Source.</param>
    /// <param name="stored">Stored table, or null for a new one.</param>
    /// <param name="requested">Requested table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The plan.</returns>
    internal static async Task<DesignPlan> CreateAsync(IDataSession session, TableModel? stored, TableModel requested, CancellationToken cancellationToken)
    {
        try
        {
            var steps = await WriteAsync(session, stored, requested, cancellationToken).ConfigureAwait(false);
            var warning = string.Empty;
            if (stored is not null && steps.Count != 0)
            {
                var users = await WarnAsync(session, stored, requested, cancellationToken).ConfigureAwait(false);
                warning = $"{users}\n{await MissingAsync(session, stored, requested, cancellationToken).ConfigureAwait(false)}".Trim();
            }

            var isCounted = stored is not null && DesignReview.LosesData(steps);
            return new(steps, warning, null) { Stored = isCounted ? await RowTotal.ReadAsync(session, stored!, cancellationToken).ConfigureAwait(false) : stored };
        }
        catch (ArgumentException error)
        {
            return new([], string.Empty, ErrorText.For(error));
        }
    }

    /// <summary>Writes the statements of a design.</summary>
    /// <param name="session">Source.</param>
    /// <param name="stored">Stored table, or null for a new one.</param>
    /// <param name="requested">Requested table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Ordered steps.</returns>
    private static async Task<IReadOnlyList<DesignStep>> WriteAsync(IDataSession session, TableModel? stored, TableModel requested, CancellationToken cancellationToken)
    {
        IReadOnlyList<CatalogItem> sequences = [];
        if ((session.Dialect.Features & DialectFeatures.Identity) == 0 && DesignEdits.IndexOf(requested.Columns, static column => column.IsIdentity) >= 0)
        {
            var main = new CatalogItem(CatalogKind.Schema, NativeReader.MainSchema, NativeReader.MainSchema, null, requested.Item.Database);
            sequences = await DesignCatalog.ProgramsAsync(session, main, CatalogKind.Sequence, cancellationToken).ConfigureAwait(false);
        }

        return DesignSteps.Write(session.Dialect, stored, requested, DesignCatalog.Names(sequences));
    }

    /// <summary>Lists views and routines that use columns that go away or change their name.</summary>
    /// <param name="session">Source.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="requested">Requested table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A sentence, or an empty text.</returns>
    private static async Task<string> WarnAsync(IDataSession session, TableModel stored, TableModel requested, CancellationToken cancellationToken)
    {
        var users = new List<string>();
        foreach (var column in Changed(stored, requested))
        {
            var dependents = session.Catalog is { } catalog ? await catalog.DependentsAsync(CatalogEntries.Column(stored, column), cancellationToken).ConfigureAwait(false) : null;
            foreach (var dependent in dependents ?? [])
            {
                var name = $"{dependent.Item.Name} ({column.Name})";
                if (dependent.Kind is DependencyKind.View or DependencyKind.Routine && !users.Contains(name))
                {
                    users.Add(name);
                }
            }
        }

        return users.Count == 0 ? string.Empty : $"These use a column that is renamed or removed, and may stop working: {Counts.List(users)}.";
    }

    /// <summary>Lists columns that become required while some rows have no value in them.</summary>
    /// <param name="session">Source.</param>
    /// <param name="stored">Stored table.</param>
    /// <param name="requested">Requested table.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>A sentence, or an empty text.</returns>
    private static async Task<string> MissingAsync(IDataSession session, TableModel stored, TableModel requested, CancellationToken cancellationToken)
    {
        var missing = new List<string>();
        foreach (var column in requested.Columns)
        {
            var before = column is { Required: true, Original: { } original } && missing.Count < MostChecked ? stored.Column(original) : null;
            if (before is { Required: false } && await RowTotal.MissingAsync(session, stored, before, cancellationToken).ConfigureAwait(false) is { } rows and > 0)
            {
                missing.Add($"{before.Name} ({Counts.Of(rows, "row")})");
            }
        }

        return missing.Count == 0 ? string.Empty : $"These columns become required, but some rows have no value in them: {Counts.List(missing)}. Fill in these values first, or the change fails.";
    }

    /// <summary>Lists the first stored columns that are renamed or removed.</summary>
    /// <param name="stored">Stored table.</param>
    /// <param name="requested">Requested table.</param>
    /// <returns>The columns.</returns>
    private static List<ColumnModel> Changed(TableModel stored, TableModel requested)
    {
        var kept = new HashSet<string>(StringComparer.Ordinal);
        foreach (var column in requested.Columns)
        {
            if (column.Original == column.Name)
            {
                _ = kept.Add(column.Name);
            }
        }

        var changed = new List<ColumnModel>();
        foreach (var column in stored.Columns)
        {
            if (!kept.Contains(column.Name) && changed.Count < MostChecked)
            {
                changed.Add(column);
            }
        }

        return changed;
    }
}
