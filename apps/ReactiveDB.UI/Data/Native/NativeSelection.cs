// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.UI.Data.Native;

/// <summary>The connection of one editor with its current database and schema. Other editors keep their own.</summary>
/// <param name="store">Database of the session.</param>
/// <param name="attachments">Databases attached to the session.</param>
internal sealed partial class NativeSelection(NativeStore store, NativeAttachments attachments) : IAsyncDisposable
{
    /// <summary>Statement that selects the database of the session again.</summary>
    private const string UsePrimary = $"USE {NativeScope.PrimaryCatalog}";

    /// <summary>Attachments that the connection knows.</summary>
    private readonly Dictionary<string, NativeAttachment> _known = NativeWords.Map<NativeAttachment>();

    /// <summary>Allows one connection attempt at a time.</summary>
    private readonly SemaphoreSlim _connecting = new(1, 1);

    /// <summary>Connection, or null until it is needed.</summary>
    private DatabaseConnection? _connection;

    /// <summary>Gets the current database and schema.</summary>
    internal NativeScope Scope { get; private set; } = NativeScope.Primary;

    /// <summary>Gets the current database.</summary>
    internal NativeStore Database => attachments.Store(Scope.Catalog);

    /// <summary>Gets the connection.</summary>
    internal DatabaseConnection Connection => _connection ?? throw new InvalidOperationException("The editor is not connected.");

    /// <summary>Gets the connection when it can hold a transaction, or null while an attached database is selected.</summary>
    internal DatabaseConnection? TransactionConnection => Scope.Catalog is null ? Connection : null;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await ResetAsync().ConfigureAwait(false);
        _connecting.Dispose();
    }

    /// <summary>Creates the connection and brings its attachments up to date.</summary>
    /// <param name="cancellationToken">Stops connecting.</param>
    /// <returns>Completion of the change.</returns>
    internal async ValueTask ConnectAsync(CancellationToken cancellationToken)
    {
        await _connecting.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Scope.Catalog is { } selected && !ReferenceEquals(attachments.Items.GetValueOrDefault(selected), _known.GetValueOrDefault(selected)))
            {
                await ResetAsync().ConfigureAwait(false);
            }

            _connection ??= await store.ConnectAsync(cancellationToken).ConfigureAwait(false);
            await attachments.SynchronizeAsync(_connection, _known, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _connecting.Release();
        }
    }

    /// <summary>Selects a database or schema.</summary>
    /// <param name="sql">USE statement, or the setting that means the same.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="FormatException">A setting names several schemas.</exception>
    internal async ValueTask<StatementResult> UseAsync(string sql, CancellationToken cancellationToken)
    {
        _ = await Connection.ExecuteSqlAsync(Normalize(sql), cancellationToken).ConfigureAwait(false);
        Scope = await NativeScope.ReadAsync(Connection, cancellationToken).ConfigureAwait(false);
        return new(sql, null, 0, $"This tab now uses {Scope.Display}.");
    }

    /// <summary>Returns to the database of the session when an attached database is selected.</summary>
    /// <param name="alias">Attached database that is about to be detached.</param>
    /// <param name="cancellationToken">Stops the change.</param>
    /// <returns>Completion of the change.</returns>
    internal async ValueTask LeaveAsync(string alias, CancellationToken cancellationToken)
    {
        if (!alias.Equals(Scope.Catalog, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _ = await Connection.ExecuteSqlAsync(UsePrimary, cancellationToken).ConfigureAwait(false);
        Scope = await NativeScope.ReadAsync(Connection, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Resolves the database of a statement and removes its name from the text.</summary>
    /// <param name="sql">One statement.</param>
    /// <param name="cancellationToken">Stops reading the names of the current schema.</param>
    /// <returns>The current scope with its names, and the database with the rewritten text or null when the statement names several databases.</returns>
    /// <exception cref="InvalidOperationException">The statement changes a table that only its application can change.</exception>
    internal async ValueTask<(NativeScope Scope, NativeTarget? Target)> BindAsync(string sql, CancellationToken cancellationToken)
    {
        var scope = await Scope.WithNamesAsync(Database.Current, Connection, cancellationToken).ConfigureAwait(false);
        var target = NativeNameBinder.Bind(sql, scope, attachments.Aliases);
        if (target is not null && attachments.Store(target.Catalog) is { ApplicationTables.Count: not 0 } database)
        {
            database.CheckChangeable(NativeStatement.ChangedTable(sql));
        }

        return (scope, target);
    }

    /// <summary>Matches the settings that select a schema.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(
        @"\ASET\s+(?:SCHEMA|SEARCH_PATH)\s*(?:=|\sTO\s)?\s*['""]?(?<name>\w+(?:\.\w+)?)['""]?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SchemaSyntax();

    /// <summary>Turns a setting that would change every editor into a selection for this one.</summary>
    /// <param name="sql">USE statement or setting.</param>
    /// <returns>USE statement.</returns>
    /// <exception cref="FormatException">The setting names several schemas.</exception>
    private static string Normalize(string sql)
    {
        if (NativeStatement.StartsWith(sql, "USE"))
        {
            return sql;
        }

        if (NativeStatement.StartsWith(sql, "RESET"))
        {
            return UsePrimary;
        }

        var match = SchemaSyntax().Match(NativeStatement.WithoutComments(sql));
        return match.Success ? $"USE {match.Groups["name"].ValueSpan}" : throw new FormatException("A tab searches one schema. Write USE followed by its name.");
    }

    /// <summary>Drops the connection when the editor closes or its selected database is no longer attached.</summary>
    /// <returns>Completion of the change.</returns>
    private async ValueTask ResetAsync()
    {
        Scope = NativeScope.Primary;
        _known.Clear();
        if (_connection is not { } connection)
        {
            return;
        }

        _connection = null;
        await connection.DisposeAsync().ConfigureAwait(false);
    }
}
