// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Runs SQL COPY, EXPORT DATABASE and IMPORT DATABASE against the staged catalog.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Option list capture.</summary>
    private const string OptionsGroup = "options";

    /// <summary>Gets the host-granted file root, or null when SQL file access is disabled.</summary>
    internal SqlFileAccess? Files { get; init; }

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

    /// <summary>Dispatches a transfer statement after checking the host grant.</summary>
    /// <param name="sql">Normalized statement.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows transferred.</returns>
    /// <exception cref="NotSupportedException">The host has not granted a file root, or the path is remote or uses an unsupported wildcard.</exception>
    private async ValueTask<long> TransferAsync(string sql, CancellationToken token)
    {
        using var typeScope = SqlNamedType.Enter(_definitions);
        if (Files is not { } files)
        {
            throw SqlInterchangeRejection.Statement(sql);
        }

        var groups = SqlTransfer.Parse(sql);
        var columns = groups["columns"].Success ? groups["columns"].Value.Split(',', StringSplitOptions.TrimEntries) : null;
        if (groups["direction"].ValueSpan.Equals("FROM", StringComparison.OrdinalIgnoreCase))
        {
            var paths = files.ResolveInputs(SqlTransfer.PathsOf(groups), token);
            return await CopyFromAsync(groups["table"].Value, columns, paths, SqlTransferOptions.ParseInputs(groups[OptionsGroup].Value, paths), token).ConfigureAwait(false);
        }

        var text = SqlTransfer.PathOf(groups);
        var path = files.Resolve(text);
        if (groups["export"].Success)
        {
            return await ExportAsync(path, SqlTransferOptions.Parse(groups[OptionsGroup].Value, null, SqlTransferOptions.Export), token).ConfigureAwait(false);
        }

        if (!groups["direction"].Success)
        {
            return await ImportAsync(path, token).ConfigureAwait(false);
        }

        var options = SqlTransferOptions.Parse(groups[OptionsGroup].Value, text, SqlTransferOptions.CopyTo);
        var query = groups["query"].Success ? groups["query"].Value : $"SELECT {(columns is null ? "*" : string.Join(", ", columns))} FROM {groups["table"].Value}";
        var source = BindSql(query, token);
        return options.Append || options.PartitionBy.Length != 0
            ? await SqlTransferFiles.WriteDirectoryAsync(source, files, path, options, token).ConfigureAwait(false)
            : await SqlTransferFiles.WriteAsync(source, path, options, token).ConfigureAwait(false);
    }

    /// <summary>Loads all sources through the INSERT path so defaults, constraints and statement atomicity apply.</summary>
    /// <param name="name">Target table.</param>
    /// <param name="columns">Explicit target columns, or null for every column in declaration order.</param>
    /// <param name="paths">Ordered local inputs.</param>
    /// <param name="options">Format options.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows inserted.</returns>
    /// <exception cref="FormatException">The target is not an SQL table, or a value cannot be converted.</exception>
    private async ValueTask<long> CopyFromAsync(string name, string[]? columns, string[] paths, SqlTransferOptions options, CancellationToken token)
    {
        using var typeScope = SqlNamedType.Enter(_definitions);
        var table = Resolve(name) as SqlTable ?? throw new FormatException("COPY FROM requires an SQL table.");
        var targets = columns ?? TransferColumns(table);
        var command = SqlCommand.Parse($"INSERT INTO {name} ({string.Join(", ", targets)}) SELECT * FROM copy_input", false);
        var input = new SqlWriteInput(new(targets, SqlTransferFiles.ReadAsync(Files!, paths, targets, table.Layout.Columns, options, token)), options, paths.Length > 1);
        return await Writable(name).ExecuteAsync(command, new(this, null, input), null, token).ConfigureAwait(false);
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

        var plan = SqlExportPlan.Create(_originals.SetItems(_writes), Relations, Sequences, _definitions.Types, definition => BindSql(definition, token).Names, options.Format);
        var staging = $"{directory}.{Guid.NewGuid():N}.tmp";
        _ = Directory.CreateDirectory(staging);
        try
        {
            var total = 0L;
            foreach (var table in plan.Tables)
            {
                var file = Path.Combine(staging, table + SqlTransferOptions.Extension(options.Format));
                var source = (SqlTable)Resolve(table);
                var selection = source.Layout.HasGenerated ? string.Join(", ", TransferColumns(source)) : "*";
                total += await SqlTransferFiles.WriteAsync(BindSql($"SELECT {selection} FROM {table}", token), file, options, token).ConfigureAwait(false);
            }

            await plan.WriteAsync(staging, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Directory.Move(staging, directory);
            return total;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }
        }
    }

    /// <summary>Validates an export directory completely, then recreates its schema, rows and sequence positions.</summary>
    /// <param name="directory">Validated export directory.</param>
    /// <param name="token">Import cancellation.</param>
    /// <returns>Rows imported.</returns>
    /// <exception cref="FileNotFoundException">The manifest or a data file is missing.</exception>
    /// <exception cref="InvalidDataException">The manifest is invalid.</exception>
    private async ValueTask<long> ImportAsync(string directory, CancellationToken token)
    {
        var plan = SqlExportPlan.Read(Path.Combine(directory, SqlExportPlan.ManifestName));
        var extension = SqlTransferOptions.Extension(plan.Format);
        var files = new string[plan.Tables.Count];
        for (var index = 0; index < files.Length; index++)
        {
            files[index] = Files!.Resolve(Path.Combine(directory, plan.Tables[index] + extension));
            if (!File.Exists(files[index]))
            {
                throw new FileNotFoundException("An export data file is missing.");
            }
        }

        foreach (var statement in plan.Schema)
        {
            _ = await ExecuteCoreAsync(statement, null, token).ConfigureAwait(false);
        }

        var total = 0L;
        var options = SqlTransferOptions.For(plan.Format);
        for (var index = 0; index < files.Length; index++)
        {
            total += await CopyFromAsync(plan.Tables[index], null, [files[index]], options, token).ConfigureAwait(false);
        }

        foreach (var (name, current) in plan.Sequences)
        {
            _sequences = Sequences.SetItem(name, Sequences[name] with { Current = current });
        }

        return total;
    }
}
