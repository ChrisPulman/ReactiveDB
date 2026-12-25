// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Imports rows in one transaction.</summary>
/// <param name="plan">What is imported.</param>
/// <param name="progress">Receives the rows and bytes.</param>
internal sealed class ImportRun(ImportPlan plan, IProgress<WorkProgress> progress) : IProgress<long>
{
    /// <summary>Rows whose numbers are known. The writer of ReactiveDB asks only about the rows of one statement, which has far fewer.</summary>
    private const int RecentRows = 1024;

    /// <summary>Converts the values.</summary>
    private readonly RowConverter _converter = new(plan);

    /// <summary>Position in the files.</summary>
    private readonly ReadPosition _position = new() { Total = plan.Rows.Bytes };

    /// <summary>First problems.</summary>
    private readonly List<ImportProblem> _problems = [];

    /// <summary>Finds repeated keys, or null when every row must be stored or the existing row of a key is searched anyway.</summary>
    private readonly RepeatedKeys? _keys = plan.SkipsErrors && plan.Mode is not (ImportMode.Update or ImportMode.AddNew) ? new(plan) : null;

    /// <summary>Numbers of the last rows that were passed on, each at the remainder of its position.</summary>
    private readonly long[] _recent = new long[RecentRows];

    /// <summary>Rows that were passed on.</summary>
    private long _passed;

    /// <summary>Rows with a problem.</summary>
    private long _rejected;

    /// <summary>Imports the rows. A failure or cancellation leaves the destination as it was.</summary>
    /// <param name="plan">What is imported.</param>
    /// <param name="progress">Receives the rows and bytes.</param>
    /// <param name="cancellationToken">Undoes the import.</param>
    /// <returns>Outcome.</returns>
    /// <exception cref="InputException">The columns are incomplete, or a row does not fit.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<ImportResult> RunAsync(ImportPlan plan, IProgress<WorkProgress> progress, CancellationToken cancellationToken) =>
        plan.Problem() is { } problem ? Task.FromException<ImportResult>(new InputException(problem)) : StartAsync(plan, progress, cancellationToken);

    /// <inheritdoc/>
    void IProgress<long>.Report(long value)
    {
        var rows = WorkProgress.Rows(value, plan.Rows.Count);
        progress.Report(_position.Total == 0
            ? rows
            : new($"{rows.Text}, {StatusText.Size(_position.Bytes)} of {StatusText.Size(_position.Total)} read", Math.Min(1, (double)_position.Bytes / _position.Total)));
    }

    /// <summary>Creates a table with its constraints before the rows, and its indexes after them. A failure removes the table.</summary>
    /// <param name="plan">What is imported.</param>
    /// <param name="progress">Receives the rows and bytes.</param>
    /// <param name="cancellationToken">Undoes the import.</param>
    /// <returns>Outcome.</returns>
    /// <exception cref="InputException">The import failed, and its table could not be removed.</exception>
    private static async Task<ImportResult> StartAsync(ImportPlan plan, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        if (plan.Definition is not { } definition)
        {
            return await new ImportRun(plan, progress).StoreAsync(cancellationToken).ConfigureAwait(false);
        }

        var (session, dialect, provider) = (plan.Session, plan.Session.Dialect, TransferSource.ProviderOf(plan.Session));

        // MySQL checks each row on its own, so a reference to the same table waits until every row is stored.
        var bare = definition with
        {
            Columns = provider is null ? Array.ConvertAll([.. definition.Columns], static column => column with { IsIdentity = false }) : definition.Columns,
            Indexes = [],
            ForeignKeys = provider == ProviderDialect.MySql ? Array.FindAll([.. definition.ForeignKeys], reference => reference.Target != definition.Item) : definition.ForeignKeys,
        };
        var create = ReferenceEquals(plan.Rows.Origin, session) ? dialect.Create(bare) : TableCopy.Create(provider, bare);
        _ = await session.ExecuteAsync(dialect.Script(create), cancellationToken).ConfigureAwait(false);
        try
        {
            var result = await new ImportRun(plan with { Mode = ImportMode.Add, Table = bare }, progress).StoreAsync(cancellationToken).ConfigureAwait(false);
            var (steps, final) = provider is null ? await ColumnDefaults.ContinueAsync(session, definition, cancellationToken).ConfigureAwait(false) : ([], definition);
            if (steps.Length != 0 || definition.Indexes.Count != 0 || bare.ForeignKeys.Count != definition.ForeignKeys.Count)
            {
                progress.Report(new("Creating indexes and references"));
                _ = await session.ExecuteAsync(dialect.Script([.. steps, .. dialect.Alter(bare, final)]), cancellationToken).ConfigureAwait(false);
            }

            return result;
        }
        catch (Exception error)
        {
            if (!await TableCopy.TryRemoveAsync(session, definition.Item).ConfigureAwait(false))
            {
                throw new InputException($"{ErrorText.For(error)} The incomplete table '{definition.Item.Name}' could not be removed. Remove it before you try again.", error);
            }

            throw;
        }
    }

    /// <summary>Describes the destination for the source.</summary>
    /// <returns>Request.</returns>
    private StoreRequest CreateRequest()
    {
        var columns = Array.ConvertAll(plan.Included, column => plan.Table?.Column(column.Name) ?? new ColumnModel(column.Name, column.Type, column.IsKey));
        var mode = plan.Mode switch
        {
            ImportMode.Create => StoreMode.Create,
            ImportMode.Replace => StoreMode.Replace,
            _ => StoreMode.Append,
        };
        var conflict = plan.Mode switch
        {
            ImportMode.Update => KeyConflict.Update,
            ImportMode.AddNew => KeyConflict.Skip,
            _ => KeyConflict.Stop,
        };
        return new(plan.Item, mode, columns, mode is StoreMode.Create || conflict is not KeyConflict.Stop ? plan.Key : [], conflict);
    }

    /// <summary>Stores the rows and remembers the earlier state of an existing ReactiveDB table.</summary>
    /// <param name="cancellationToken">Undoes the import.</param>
    /// <returns>Outcome.</returns>
    private async Task<ImportResult> StoreAsync(CancellationToken cancellationToken)
    {
        var request = CreateRequest();
        var shape = new RowShape(_converter.Names, _converter.Types, ConvertAsync(cancellationToken)) { NumberOf = NumberOf };
        long stored = 0;
        if (plan is { Session: NativeSession session, Table: { } table, Definition: null })
        {
            await session.Undo.TrackAsync($"Import into {table.Item.Name}", [table], StoreRowsAsync, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await StoreRowsAsync(cancellationToken).ConfigureAwait(false);
        }

        return new(stored, _rejected, _problems);

        async ValueTask StoreRowsAsync(CancellationToken token)
        {
            try
            {
                stored = await plan.Session.StoreAsync(request, shape, this, token).ConfigureAwait(false);
            }
            catch (Exception error) when (ImportFailure.Explain(error, plan.Mode) is { } explained)
            {
                throw explained;
            }
        }
    }

    /// <summary>Finds the number of a row in the file from its position among the stored rows.</summary>
    /// <param name="position">Position of one of the last rows, starting with one.</param>
    /// <returns>Row number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private long NumberOf(long position) => _recent[position % RecentRows];

    /// <summary>Converts every row and leaves out the ones that do not fit.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows for the destination.</returns>
    /// <exception cref="InputException">A row does not fit and rows must not be left out.</exception>
    private async IAsyncEnumerable<object?[]> ConvertAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var width = _converter.Names.Length;
        await foreach (var row in plan.Rows.Read(_position, cancellationToken).ConfigureAwait(false))
        {
            var values = new object?[width];
            if ((_converter.Convert(row, values) ?? _keys?.Find(row.Number, values)) is not { } problem)
            {
                _passed++;
                _recent[_passed % RecentRows] = row.Number;
                yield return values;
                continue;
            }

            if (!plan.SkipsErrors)
            {
                throw new InputException($"{problem.Text} {plan.Advice}");
            }

            _rejected++;
            if (_problems.Count < ImportResult.MaximumProblems)
            {
                _problems.Add(problem);
            }
        }
    }
}
