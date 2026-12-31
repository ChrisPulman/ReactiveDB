// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Runs SQL COPY, EXPORT DATABASE and IMPORT DATABASE against the staged catalog.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Option list capture.</summary>
    private const string OptionsGroup = "options";

    /// <summary>Transfer direction capture.</summary>
    private const string DirectionGroup = "direction";

    /// <summary>Transfer table capture.</summary>
    private const string TableGroup = "table";

    /// <summary>Schema search path of an export or import, whose names never depend on the session.</summary>
    private static readonly string[] MainPath = [SqlInformation.Schema];

    /// <summary>Whether an export or import runs, which reads and creates persistent objects only.</summary>
    private bool _transfer;

    /// <summary>Gets the host-granted file root, or null when SQL file access is disabled.</summary>
    internal SqlFileAccess? Files { get; init; }

    /// <summary>Gets the host grant for remote object transfers.</summary>
    internal ISqlRemoteFileAccess? RemoteFiles { get; init; }

    /// <summary>Gets the search path that a connection selected before the transaction, or null for the one of the session.</summary>
    internal string[]? SelectedPath { get; init; }

    /// <summary>Gets the COPY diagnostics owned by this attempt.</summary>
    internal List<SqlRejectQuery>? CopyRejects { get; private set; }

    /// <summary>Gets the schemas that resolve an unqualified name.</summary>
    private string[] SearchPath => _transfer ? MainPath : SelectedPath ?? Basis.SearchPath;

    /// <summary>Gets writable columns for logical data transfer.</summary>
    /// <param name="table">Table whose generated values are recomputed on import.</param>
    /// <returns>Ordinary columns in declaration order.</returns>
    /// <exception cref="NotSupportedException">The table contains only generated columns.</exception>
    private static string[] TransferColumns(SqlTable table)
    {
        var columns = Array.ConvertAll(Array.FindAll(table.Layout.Columns, static column => column.GeneratedExpression is null), static column => column.Name);
        return columns.Length == 0
            ? throw new NotSupportedException("File transfer requires at least one ordinary column; tables containing only generated columns are unsupported.")
            : columns;
    }

    /// <summary>Labels a transfer source with its written names.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>The same query when no name is encoded.</returns>
    private static SqlResult Written(SqlResult source, CancellationToken token)
    {
        if (source.Rows is SqlDeferred pending)
        {
            return pending.Then(resolved => Written(resolved, token));
        }

        var names = SqlQuotedNames.Decode(source.Names);
        return ReferenceEquals(names, source.Names) ? source : source with { Names = names, Rows = SqlSet.Remap(source.Rows, names, source.Names, token) };
    }

    /// <summary>Gets the query for a table or parenthesized COPY TO statement.</summary>
    /// <param name="groups">Parsed SQL fields.</param>
    /// <param name="columns">Optional projection.</param>
    /// <returns>The source SQL.</returns>
    private static string CopyQuery(GroupCollection groups, string[]? columns) =>
        groups["query"].Success ? groups["query"].Value : $"SELECT {(columns is null ? "*" : string.Join(", ", columns))} FROM {groups[TableGroup].Value}";

    /// <summary>Adds published file names and row counts to a returning statement.</summary>
    /// <param name="output">Optional result buffer.</param>
    /// <param name="published">Files successfully published by this statement.</param>
    private static void AddPublished(List<IReadOnlyDictionary<string, object?>>? output, List<(string Path, long Count)>? published)
    {
        if (output is null || published is null)
        {
            return;
        }

        foreach (var (path, count) in published)
        {
            output.Add(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["filename"] = path, ["count"] = count });
        }
    }

    /// <summary>Dispatches a transfer statement after checking the host grant.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <param name="output">Optional returned file rows.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows transferred.</returns>
    /// <exception cref="NotSupportedException">The host has not granted a file root, or the path is remote or uses an unsupported wildcard.</exception>
    private async ValueTask<long> TransferAsync(string sql, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        using var typeScope = SqlNamedType.Enter(_definitions);
        if (Files is null && RemoteFiles is null)
        {
            throw SqlInterchangeRejection.Statement(sql);
        }

        var groups = SqlTransfer.Parse(sql);
        AuthorizeTransfer(groups);
        var columns = groups["columns"].Success ? groups["columns"].Value.Split(',', StringSplitOptions.TrimEntries) : null;
        if (RemoteFiles is { } remote && groups[DirectionGroup].Success)
        {
            var locations = SqlTransfer.PathsOf(groups);
            if (Array.Exists(locations, SqlFileAccess.IsRemote))
            {
                return await TransferRemoteAsync(groups, columns, locations, remote, output, token).ConfigureAwait(false);
            }
        }

        var files = Files ?? throw SqlInterchangeRejection.Statement(sql);
        return await TransferLocalAsync(groups, columns, files, output, token).ConfigureAwait(false);
    }

    /// <summary>Checks capabilities for COPY, the only transfer available to restricted sessions.</summary>
    /// <param name="groups">Parsed transfer statement.</param>
    private void AuthorizeTransfer(GroupCollection groups)
    {
        if (SqlPermissionContext.Current is not { } permissions)
        {
            return;
        }

        foreach (var destination in SqlTransfer.PathsOf(groups))
        {
            if (destination.Contains('*') || destination.Contains('?'))
            {
                throw SqlSecurityCatalog.Denied();
            }

            permissions.Require(SqlSecurityObjectKind.Destination, destination, SqlPrivilege.Use);
        }

        if (!groups[DirectionGroup].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var name = groups[TableGroup].Value;
        var target = Resolve(name);
        permissions.Relation(name, target, SqlPrivilege.Insert);
        AuthorizeStoredExpressions(target, SqlPrivilege.Insert, permissions);
        if (Related(name))
        {
            throw SqlSecurityCatalog.Denied();
        }
    }

    /// <summary>Requires an empty destination for an import that includes authorization.</summary>
    /// <param name="plan">Validated export manifest.</param>
    /// <exception cref="InvalidOperationException">Authorization metadata would overlap existing catalog objects.</exception>
    private void ValidateSecurityImport(SqlExportPlan plan)
    {
        if (!plan.Security.IsEmpty && (!_definitions.Security.IsEmpty || !_originals.IsEmpty || _writes.Count != 0
            || !_definitions.IsEmpty || !Sequences.IsEmpty))
        {
            throw new InvalidOperationException("Importing a security catalog requires an empty database.");
        }
    }

    /// <summary>Runs a transfer over the granted local directory.</summary>
    /// <param name="groups">Parsed SQL fields.</param>
    /// <param name="columns">Optional projection or target columns.</param>
    /// <param name="files">Local file grant.</param>
    /// <param name="output">Optional returned file rows.</param>
    /// <param name="token">Transfer cancellation.</param>
    /// <returns>Rows transferred.</returns>
    private async ValueTask<long> TransferLocalAsync(GroupCollection groups, string[]? columns, SqlFileAccess files, List<IReadOnlyDictionary<string, object?>>? output, CancellationToken token)
    {
        if (groups[DirectionGroup].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase))
        {
            var paths = files.ResolveInputs(SqlTransfer.PathsOf(groups), token);
            var inputs = SqlTransferOptions.ParseInputs(SqlQuotedNames.Restore(groups[OptionsGroup].Value), paths);
            inputs.BindEncryption(Basis.Session, true);
            return await CopyFromAsync(groups[TableGroup].Value, columns, paths, inputs, token).ConfigureAwait(false);
        }

        var text = SqlTransfer.PathOf(groups);
        var path = files.Resolve(text);
        if (!groups[DirectionGroup].Success)
        {
            _transfer = true;
            try
            {
                return groups["export"].Success
                    ? await ExportAsync(path, SqlTransferOptions.Parse(SqlQuotedNames.Restore(groups[OptionsGroup].Value), null, SqlTransferOptions.Export), token).ConfigureAwait(false)
                    : await ImportAsync(path, token).ConfigureAwait(false);
            }
            finally
            {
                _transfer = false;
            }
        }

        var options = SqlTransferOptions.Parse(SqlQuotedNames.Restore(groups[OptionsGroup].Value), text, SqlTransferOptions.CopyTo);
        options.BindEncryption(Basis.Session, false);
        var source = Written(BindSql(CopyQuery(groups, columns), token), token);
        List<(string Path, long Count)>? published = options.ReturnFiles && output is not null ? [] : null;
        long count;
        if (options.Append || options.PartitionBy.Length != 0)
        {
            count = await SqlTransferFiles.WriteDirectoryAsync(source, files, path, options, token, returned: published).ConfigureAwait(false);
        }
        else
        {
            count = await SqlTransferFiles.WriteAsync(source, path, options, token).ConfigureAwait(false);
            published?.Add((path, count));
        }

        AddPublished(output, published);
        return count;
    }

    /// <summary>Runs a transfer involving one explicitly granted remote object.</summary>
    /// <param name="groups">Parsed SQL fields.</param>
    /// <param name="columns">Optional projection or target columns.</param>
    /// <param name="locations">SQL locations.</param>
    /// <param name="remote">Host registration.</param>
    /// <param name="output">Optional returned file rows.</param>
    /// <param name="token">Transfer cancellation.</param>
    /// <returns>Rows transferred.</returns>
    /// <exception cref="NotSupportedException">The requested operation has no remote publication contract.</exception>
    /// <exception cref="UnauthorizedAccessException">Remote publication lacks a local staging grant.</exception>
    private async ValueTask<long> TransferRemoteAsync(
        GroupCollection groups,
        string[]? columns,
        string[] locations,
        ISqlRemoteFileAccess remote,
        List<IReadOnlyDictionary<string, object?>>? output,
        CancellationToken token)
    {
        if (locations.Length != 1)
        {
            throw new NotSupportedException("Remote COPY accepts one object per statement.");
        }

        var location = locations[0];
        var path = SqlRemoteLocation.FormatHint(location);
        var settings = SqlQuotedNames.Restore(groups[OptionsGroup].Value);
        if (groups[DirectionGroup].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase))
        {
            var input = SqlTransferOptions.Parse(settings, path, SqlTransferOptions.CopyFrom);
            input.BindEncryption(Basis.Session, true);
            return await CopyFromAsync(groups[TableGroup].Value, columns, locations, input, token, remote).ConfigureAwait(false);
        }

        var options = SqlTransferOptions.Parse(settings, path, SqlTransferOptions.CopyTo);
        options.BindEncryption(Basis.Session, false);
        if (options.Overwrite || options.Append || options.PartitionBy.Length != 0)
        {
            throw new NotSupportedException("Remote COPY TO is create-only. OVERWRITE, APPEND and PARTITION_BY require local output.");
        }

        var files = Files ?? throw new UnauthorizedAccessException("Remote COPY TO requires a local file transfer root for staging.");
        var source = Written(BindSql(CopyQuery(groups, columns), token), token);
        var count = await SqlTransferFiles.WriteRemoteAsync(source, files, remote, location, options, Basis.RandomState.ProtectTemporary, token).ConfigureAwait(false);
        if (options.ReturnFiles && output is not null)
        {
            AddPublished(output, [("remote", count)]);
        }

        return count;
    }

    /// <summary>Loads all sources through the INSERT path so defaults, constraints and statement atomicity apply.</summary>
    /// <param name="name">Target table.</param>
    /// <param name="columns">Explicit target columns, or null for every column in declaration order.</param>
    /// <param name="paths">Ordered local inputs.</param>
    /// <param name="options">Format options.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="remote">Remote grant, or null for local inputs.</param>
    /// <returns>Rows inserted.</returns>
    /// <exception cref="FormatException">The target is not an SQL table, or a value cannot be converted.</exception>
    private async ValueTask<long> CopyFromAsync(string name, string[]? columns, string[] paths, SqlTransferOptions options, CancellationToken token, ISqlRemoteFileAccess? remote = null)
    {
        using var typeScope = SqlNamedType.Enter(_definitions);
        var table = Resolve(name) as SqlTable ?? throw new FormatException("COPY FROM requires an SQL table.");
        var targets = columns ?? TransferColumns(table);
        var command = SqlCommand.Parse($"INSERT INTO {name} ({string.Join(", ", targets)}) SELECT * FROM copy_input", false);
        var written = SqlQuotedNames.Decode(targets);
        options.Rejects = options.StoreRejects ? Basis.Session.Rejects.BeginQuery() : null;
        if (options.Rejects is { } rejects)
        {
            (CopyRejects ??= []).Add(rejects);
        }

        var rows = remote is null
            ? SqlTransferFiles.ReadAsync(Files!, paths, written, table.Layout.Columns, options, token)
            : SqlTransferFiles.ReadRemoteAsync(remote, paths[0], written, table.Layout.Columns, options, token);
        var input = new SqlWriteInput(new(targets, ReferenceEquals(written, targets) ? rows : SqlSet.Remap(rows, targets, written, token)), options, paths.Length > 1);
        return await InsertCopyAsync(name, command, input, options, token).ConfigureAwait(false);
    }

    /// <summary>Preserves insert failures and annotates the current source record.</summary>
    /// <param name="name">Destination table.</param>
    /// <param name="command">Bound insert.</param>
    /// <param name="input">Streaming source.</param>
    /// <param name="options">Statement context.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number inserted.</returns>
    private async ValueTask<long> InsertCopyAsync(string name, Match command, SqlWriteInput input, SqlTransferOptions options, CancellationToken token)
    {
        try
        {
            return await Writable(name).ExecuteAsync(command, new(this, null, input), null, token).ConfigureAwait(false);
        }
        catch (InvalidOperationException error) when (error.Data.Contains(nameof(SqlDiagnostic.Constraint)))
        {
            // A uniqueness check can run after the input cursor is exhausted.
            var diagnostic = options.CurrentInput is { } current
                ? new FileDiagnostic("COPY_CONSTRAINT", current.File, current.Record, current.Line, string.Empty)
                : new FileDiagnostic("COPY_CONSTRAINT", string.Empty, 0, null, string.Empty);
            diagnostic.Attach(error);
            throw;
        }
        catch (Exception error) when (options.CurrentInput is { } position && SqlFileCsv.RecoverableConversion(error))
        {
            var json = options.Format == SqlTransferFormat.Json;
            var code = json ? "JSON_CONVERSION" : "CSV_CONVERSION";
            new FileDiagnostic(code, position.File, position.Record, position.Line, json ? "$" : string.Empty).Attach(error);
            throw;
        }
    }

    /// <summary>Writes a schema script, one data file per table and a completion manifest, then publishes the directory.</summary>
    /// <param name="directory">Validated destination that must not exist.</param>
    /// <param name="options">Data format.</param>
    /// <param name="token">Export cancellation.</param>
    /// <returns>Rows exported.</returns>
    /// <exception cref="IOException">The destination already exists.</exception>
    private async ValueTask<long> ExportAsync(string directory, SqlTransferOptions options, CancellationToken token)
    {
        using var typeScope = SqlNamedType.Enter(_definitions);
        if (Path.Exists(directory))
        {
            throw new IOException("The export directory already exists.");
        }

        var plan = await SqlExportPlan.CreateAsync(
            this,
            _originals.SetItems(_writes),
            Sequences,
            _definitions,
            definition => QueryNamesAsync(definition, token),
            ViewSources,
            options.Format).ConfigureAwait(false);
        var staging = $"{directory}.{Guid.NewGuid():N}.tmp";
        _ = Directory.CreateDirectory(staging);
        Exception? failure = null;
        try
        {
            var total = 0L;
            for (var index = 0; index < plan.Tables.Count; index++)
            {
                var table = plan.Tables[index];
                var file = Path.Combine(staging, plan.DataFile(index));
                var source = (SqlTable)Resolve(table);
                var selection = source.Layout.HasGenerated ? string.Join(", ", TransferColumns(source)) : "*";
                total += await SqlTransferFiles.WriteAsync(Written(BindSql($"SELECT {selection} FROM {table}", token), token), file, options, token).ConfigureAwait(false);
            }

            await plan.WriteAsync(staging, token).ConfigureAwait(false);
            FileReplacement.MoveDirectory(staging, directory, token);
            return total;
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            FileReplacement.DeleteStagedDirectory(staging, failure);
        }
    }

    /// <summary>Validates an export directory completely, then recreates its objects or leaves the staged catalog as it was.</summary>
    /// <param name="directory">Validated export directory.</param>
    /// <param name="token">Import cancellation.</param>
    /// <returns>Rows imported.</returns>
    /// <exception cref="FileNotFoundException">The manifest or a data file is missing.</exception>
    /// <exception cref="InvalidDataException">The manifest is invalid.</exception>
    private async ValueTask<long> ImportAsync(string directory, CancellationToken token)
    {
        var plan = SqlExportPlan.Read(Files!.ResolveLocal(Path.Combine(directory, SqlExportPlan.ManifestName)));
        ValidateSecurityImport(plan);

        var files = new string[plan.Tables.Count];
        for (var index = 0; index < files.Length; index++)
        {
            files[index] = Files.ResolveLocal(Path.Combine(directory, plan.DataFile(index)));
            if (!File.Exists(files[index]))
            {
                throw new FileNotFoundException("An export data file is missing.");
            }
        }

        // A host transaction can catch the error and commit, so it must not keep a part of the import.
        var point = CaptureSavepoint();
        try
        {
            return await ImportPlanAsync(plan, files, token).ConfigureAwait(false);
        }
        catch
        {
            RestoreSavepoint(point);
            throw;
        }
    }

    /// <summary>Recreates the schema, rows, sequence positions and authorization of a validated export.</summary>
    /// <param name="plan">Validated manifest.</param>
    /// <param name="files">Data file of each table.</param>
    /// <param name="token">Import cancellation.</param>
    /// <returns>Rows imported.</returns>
    /// <exception cref="InvalidDataException">A sequence position is not valid.</exception>
    private async ValueTask<long> ImportPlanAsync(SqlExportPlan plan, string[] files, CancellationToken token)
    {
        foreach (var statement in plan.Schema)
        {
            _ = await ExecuteCoreAsync(statement, null, token).ConfigureAwait(false);
        }

        var total = 0L;
        var options = SqlTransferOptions.ForImport(plan.Format);
        for (var index = 0; index < files.Length; index++)
        {
            total += await CopyFromAsync(plan.Tables[index], null, [files[index]], options, token).ConfigureAwait(false);
        }

        foreach (var statement in plan.Constraints)
        {
            _ = await ExecuteCoreAsync(statement, null, token).ConfigureAwait(false);
        }

        foreach (var (name, current) in plan.Sequences)
        {
            if (!Sequences.TryGetValue(name, out var sequence) || current < sequence.Minimum || current > sequence.Maximum)
            {
                throw new InvalidDataException("The export manifest has a value outside the range of its sequence.");
            }

            _sequences = Sequences.SetItem(name, sequence with { Current = current });
        }

        if (!plan.Security.IsEmpty)
        {
            _definitions = _definitions with { Security = plan.Security };
        }

        return total;
    }

    /// <summary>Binds a stored view query and discovers its column names.</summary>
    /// <param name="definition">View query.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Natural column names, and whether they depend on the rows.</returns>
    private async ValueTask<(string[] Names, bool Dynamic)> QueryNamesAsync(string definition, CancellationToken token)
    {
        var result = BindSql(definition, token);
        return result.Rows is SqlDeferred pending ? ((await pending.ResolveAsync(token).ConfigureAwait(false)).Names, true) : (result.Names, false);
    }

    /// <summary>Lists the relations that a stored view reads.</summary>
    /// <param name="definition">Bound view query.</param>
    /// <returns>Catalog keys.</returns>
    private List<string> ViewSources(string definition)
    {
        var sources = new List<string>();
        new SqlNameBinder(definition, NameScope(), null).Dependencies(true, sources.Add, null);
        return sources;
    }
}
