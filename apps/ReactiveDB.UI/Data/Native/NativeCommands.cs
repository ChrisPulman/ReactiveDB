// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Runs the statements that concern the session or a whole database: attachments and maintenance.</summary>
/// <param name="store">Database of the session.</param>
/// <param name="attachments">Databases attached to the session.</param>
/// <param name="selection">Current database of the editor.</param>
internal sealed partial class NativeCommands(NativeStore store, NativeAttachments attachments, NativeSelection selection)
{
    /// <summary>Path that stands for a new database in memory.</summary>
    private const string MemoryPath = ":memory:";

    /// <summary>Attaches a database to the session.</summary>
    /// <param name="sql">ATTACH statement.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="FormatException">The statement is not complete.</exception>
    /// <exception cref="InvalidOperationException">The path is relative and there is no working folder.</exception>
    internal async ValueTask<StatementResult> AttachAsync(string sql, CancellationToken cancellationToken)
    {
        var match = AttachSyntax().Match(NativeStatement.WithoutComments(sql));
        if (!match.Success)
        {
            throw new FormatException("Write ATTACH 'file.dbrx' AS name, optionally followed by (READ_ONLY).");
        }

        var path = match.Groups["path"].Value.Replace("''", "'", StringComparison.Ordinal);
        if (path is not MemoryPath && !Path.IsPathFullyQualified(path))
        {
            path = Path.GetFullPath(path, store.WorkingFolder ?? throw new InvalidOperationException("Write the full path of the database, or choose a working folder first."));
        }

        var isReadOnly = match.Groups["mode"].ValueSpan.Equals("READ_ONLY", StringComparison.OrdinalIgnoreCase);
        var attachment = await attachments.AttachAsync(match.Groups["alias"].Value, path, isReadOnly, cancellationToken).ConfigureAwait(false);
        var mode = isReadOnly ? ", read-only" : string.Empty;
        return new(sql, null, 0, $"Attached {attachment.Location} as '{attachment.Alias}'{mode}. Every tab of this source can use it.");
    }

    /// <summary>Removes an attachment from the session, leaving it first when this editor uses it.</summary>
    /// <param name="sql">DETACH statement.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="FormatException">The statement is not complete.</exception>
    internal async ValueTask<StatementResult> DetachAsync(string sql, CancellationToken cancellationToken)
    {
        var match = DetachSyntax().Match(NativeStatement.WithoutComments(sql));
        if (!match.Success)
        {
            throw new FormatException("Write DETACH followed by the name of an attached database.");
        }

        var alias = match.Groups["alias"].Value;
        await selection.LeaveAsync(alias, cancellationToken).ConfigureAwait(false);
        await attachments.DetachAsync(alias, cancellationToken).ConfigureAwait(false);
        return new(sql, null, 0, $"Detached '{alias}'.");
    }

    /// <summary>Runs a maintenance command on the database that it names, or on the current one.</summary>
    /// <param name="sql">Command text.</param>
    /// <param name="cancellationToken">Stops the command.</param>
    /// <returns>Its outcome.</returns>
    /// <exception cref="InvalidOperationException">The command names several databases.</exception>
    /// <exception cref="FormatException">The checkpoint call has invalid arguments.</exception>
    internal async ValueTask<StatementResult> MaintainAsync(string sql, CancellationToken cancellationToken)
    {
        if (NativeStatement.StartsWith(sql, "CALL"))
        {
            var match = CheckpointCallSyntax().Match(NativeStatement.WithoutComments(sql));
            if (!match.Success)
            {
                throw new FormatException("Write CALL checkpoint() or CALL force_checkpoint(), optionally with a database name in quotes.");
            }

            var catalog = match.Groups["catalog"].Success ? match.Groups["catalog"].Value.Replace("''", "'", StringComparison.Ordinal) : selection.Scope.Catalog;
            if (string.Equals(catalog, NativeScope.PrimaryCatalog, StringComparison.OrdinalIgnoreCase))
            {
                catalog = null;
            }

            var targetStore = attachments.Writable(catalog);
            var affected = await targetStore.Writer.RunAsync(token => selection.Connection.ExecuteSqlAsync(sql, token), cancellationToken).ConfigureAwait(false);
            return new(sql, null, affected, "Merged the change log into the database file.");
        }

        // These commands do not accept comments before their first word.
        var (_, target) = await selection.BindAsync(NativeStatement.FromFirstWord(sql), cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            throw new InvalidOperationException("Name one database only.");
        }

        if (NativeStatement.ChangesOnlySettings(target.Sql))
        {
            return new(sql, null, await attachments.Store(target.Catalog).Executor.ExecuteSqlAsync(target.Sql, cancellationToken).ConfigureAwait(false));
        }

        await NativeMaintenance.CheckpointAsync(attachments.Writable(target.Catalog), null, cancellationToken).ConfigureAwait(false);
        return new(sql, null, 0, "Merged the change log into the database file.");
    }

    /// <summary>Matches a checkpoint call with an optional database name.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\ACALL\s+(?:force_)?checkpoint\s*\(\s*(?:'(?<catalog>(?:[^']|'')*)')?\s*\)\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CheckpointCallSyntax();

    /// <summary>Matches an attachment statement.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(
        @"\AATTACH\s+(?:DATABASE\s+)?'(?<path>(?:[^']|'')+)'\s+AS\s+(?<alias>\w+)\s*(?:\(\s*(?<mode>READ_ONLY|READ_WRITE)\s*\))?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AttachSyntax();

    /// <summary>Matches the end of an attachment.</summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\ADETACH\s+(?:DATABASE\s+)?(?<alias>\w+)\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DetachSyntax();
}
