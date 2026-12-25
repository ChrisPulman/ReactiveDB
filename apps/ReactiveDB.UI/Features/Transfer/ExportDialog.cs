// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Asks how rows are exported and writes them while the user continues to work.</summary>
internal static class ExportDialog
{
    /// <summary>Field that chooses between all rows and the received ones.</summary>
    private const string Scope = "scope";

    /// <summary>Field with the chosen columns.</summary>
    private const string Columns = "columns";

    /// <summary>Field with the chosen tables.</summary>
    private const string Tables = "tables";

    /// <summary>Field that puts every table into one file.</summary>
    private const string Together = "together";

    /// <summary>Value of the scope that keeps only received rows.</summary>
    private const string Received = "received";

    /// <summary>What is lost when an export stops.</summary>
    private const string Loss = "No file is written.";

    /// <summary>Exports the rows of the active page, or a table or view.</summary>
    /// <param name="target">Rows to export.</param>
    /// <param name="report">Tells what was written.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task RunAsync(CommandTarget target, FilesReport report)
    {
        var (shell, offer) = (target.Shell, OfferOf(target));
        if (offer is null)
        {
            shell.Work.Report("Only a script made of queries can be exported, because exporting can run it again.");
            return;
        }

        var hasChoice = !offer.IsComplete && offer.Rows is { IsLocal: true, Count: > 0 };
        FormField[] fields =
        [
            ExportForm.CreateFormat(),
            CreatePath(shell, offer.Session, offer.Name),
            ExportForm.CreateReplace(),
            .. hasChoice
                ? [FormField.Choice(Scope, "Rows", new("All rows (runs the query again)", string.Empty), new($"Only the {StatusText.Rows(offer.Rows!.Count)} already received", Received))]
                : Array.Empty<FormField>(),
            .. ExportForm.CreateOptions(TransferSource.ProviderOf(offer.Session)),
            FormField.Number(ExportForm.PartRows, "Rows in each file") with
            {
                IsVisible = ExportForm.HasMore,
                IsWhole = true,
                Minimum = 1,
                Placeholder = "All rows in one file",
                Help = "Divides a long result into numbered files.",
            },
            FormField.Columns(Columns, "Columns") with
            {
                Load = (_, token) => ColumnsAsync(offer, token),
                IsVisible = _ => HasColumns(offer),
                Validate = values => HasColumns(offer) && values.Columns(Columns).Count == 0 ? "Select at least one column." : null,
            },
        ];
        var form = new FormSpec($"Export {offer.Name}", "Export", fields) { Submit = static (values, _, _) => CheckAsync([PathOf(values)], values) };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var isReceived = offer.IsComplete || values.Text(Scope) == Received;
        var columns = values.Columns(Columns);
        var file = new ExportFile(PathOf(values), [async token =>
        {
            var rows = await OpenAsync(offer, isReceived, token).ConfigureAwait(false);
            return columns.Count == 0 || Matches(rows.Names, columns) ? rows : rows.Select(columns);
        },]);
        await SaveAsync(report, shell, new($"Exporting {offer.Name}") { Uses = offer.Session, Loss = Loss }, [file], values);
    }

    /// <summary>Exports several tables, either to one file or to a folder.</summary>
    /// <param name="target">Database, schema or folder with the tables.</param>
    /// <param name="report">Tells what was written.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task RunSeveralAsync(CommandTarget target, FilesReport report)
    {
        var (shell, session) = (target.Shell, target.Source);
        var relations = new Dictionary<string, CatalogItem>(StringComparer.Ordinal);
        FormField[] fields =
        [
            FormField.Columns(Tables, "Tables and views") with
            {
                Load = async (_, token) => await RelationsAsync(session, target.Item, relations, token).ConfigureAwait(false),
                Validate = static values => values.Columns(Tables).Count == 0 ? "Select at least one table." : null,
            },
            ExportForm.CreateFormat(),
            FormField.Check(Together, "Put every table into one file", true) with
            {
                Help = "A workbook has a sheet for each table. A script creates the tables one after the other.",
                IsVisible = static values => ExportForm.FormatOf(values).Uses(ExportSettings.SeveralTables),
            },
            FormField.Folder(ExportForm.Path, "Folder") with
            {
                IsRequired = true,
                Default = ExportForm.Folder(shell, session),
                Validate = static values => ExportForm.CheckPath(values.Text(ExportForm.Path)),
            },
            ExportForm.CreateReplace(),
            .. ExportForm.CreateOptions(TransferSource.ProviderOf(session)),
        ];
        var form = new FormSpec($"Export tables of {target.Name}", "Export", fields) { Submit = (values, _, _) => CheckAsync(FilesOf(values), values) };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var names = values.Columns(Tables);
        var paths = FilesOf(values);
        var tables = new Func<CancellationToken, Task<TransferRows>>[names.Count];
        for (var index = 0; index < tables.Length; index++)
        {
            var relation = relations[names[index]];
            tables[index] = token => TransferSource.FromRelationAsync(session, relation, token);
        }

        var files = paths.Length == 1 && names.Count != 1
            ? [new ExportFile(paths[0], tables)]
            : Array.ConvertAll([.. Enumerable.Range(0, paths.Length)], index => new ExportFile(paths[index], [tables[index]]));
        await SaveAsync(report, shell, new($"Exporting {StatusText.Count(names.Count, "table")}") { Uses = session, Loss = Loss }, files, values);

        string[] FilesOf(FormValues current)
        {
            var folder = Path.GetFullPath(current.Text(ExportForm.Path));
            var chosen = current.Columns(Tables);
            if (current.Flag(Together) && ExportForm.FormatOf(current).Uses(ExportSettings.SeveralTables))
            {
                return [ExportForm.WithExtension(Path.Combine(folder, Safe(target.Name)), current)];
            }

            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new string[chosen.Count];
            for (var index = 0; index < result.Length; index++)
            {
                result[index] = ExportForm.WithExtension(Path.Combine(folder, UniqueNames.Add(used, Safe(chosen[index]))), current);
            }

            return result;
        }
    }

    /// <summary>Finds the rows of a command: those of the active page, or those of the selected table.</summary>
    /// <param name="target">Target of the command.</param>
    /// <returns>Rows, or null when there are none.</returns>
    internal static RowsOffer? OfferOf(CommandTarget target)
    {
        // The active page can show other rows than the table that is selected in the explorer.
        var isPage = target.Relation is null || (!target.Shell.UsesExplorer && target.Relation == target.Page?.Item && ReferenceEquals(target.Session, target.Page.Session));
        return target switch
        {
            { Offer: { } offer } when isPage => offer,
            { Relation: { } relation, Session: { } session } => new(relation.Name, session, relation, session.SelectSql(relation), null),
            _ => null,
        };
    }

    /// <summary>Opens the rows of an offer without running a query again when all rows were received.</summary>
    /// <param name="offer">Rows of a page or table.</param>
    /// <param name="isReceived">Whether only the received rows are used.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Rows.</returns>
    internal static Task<TransferRows> OpenAsync(RowsOffer offer, bool isReceived, CancellationToken cancellationToken)
    {
        if (isReceived && offer.Rows is { } rows)
        {
            return TransferSource.FromReceivedAsync(offer, rows, cancellationToken);
        }

        return TransferSource.IsWhole(offer)
            ? TransferSource.FromRelationAsync(offer.Session, offer.Relation!, cancellationToken)
            : TransferSource.FromQueryAsync(offer.Session, offer.Name, offer.Sql, offer.Parameters, cancellationToken);
    }

    /// <summary>
    /// Lists the tables and views below a catalog entry. A MySQL source shows every database of its server, so its own database comes first and only that one is chosen.
    /// </summary>
    /// <param name="session">Source.</param>
    /// <param name="parent">Database, schema, folder or table, or null for the source.</param>
    /// <param name="relations">Receives the entries by the name that the form shows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Choices.</returns>
    internal static async Task<IReadOnlyList<FormChoice>> RelationsAsync(
        IDataSession session,
        CatalogItem? parent,
        Dictionary<string, CatalogItem> relations,
        CancellationToken cancellationToken)
    {
        var isServer = parent is null && session.Dialect == SqlDialects.MySql;
        var found = new List<CatalogItem>();
        var chosen = 0;
        await foreach (var relation in RelationList.ReadAsync(session, parent, cancellationToken).ConfigureAwait(false))
        {
            if (isServer && !ProviderSession.IsNamedLikeDatabase(session, relation.Schema))
            {
                found.Add(relation);
                continue;
            }

            found.Insert(chosen, relation);
            chosen++;
        }

        relations.Clear();
        var choices = new List<FormChoice>(found.Count);
        foreach (var relation in found)
        {
            var name = relations.ContainsKey(relation.Name) ? $"{relation.Schema}.{relation.Name}" : relation.Name;
            relations[name] = relation;
            choices.Add(new(name, null, relation.Kind is CatalogKind.View ? "view" : relation.Schema ?? string.Empty, choices.Count < chosen));
        }

        return choices;
    }

    /// <summary>Reports whether the columns are known without running a query.</summary>
    /// <param name="offer">Rows.</param>
    /// <returns>Whether columns can be chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasColumns(RowsOffer offer) => offer.Rows is { Columns.Current.Length: > 0 } || TransferSource.IsWhole(offer);

    /// <summary>Creates the field with the destination file.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="name">Suggested name.</param>
    /// <returns>Field.</returns>
    private static FormField CreatePath(AppShell shell, IDataSession session, string name)
    {
        var types = new (string Name, string[] Extensions)[ExportFormat.All.Count];
        for (var index = 0; index < types.Length; index++)
        {
            types[index] = (ExportFormat.All[index].Name, [ExportFormat.All[index].Extension]);
        }

        var path = Path.Combine(ExportForm.Folder(shell, session), Safe(name));
        return FormField.SaveFile(ExportForm.Path, "Save to", types) with
        {
            IsRequired = true,
            Suggest = values => ExportForm.WithExtension(path, values),
            Validate = static values => ExportForm.CheckPath(values.Text(ExportForm.Path)),
            Help = "The extension follows the format.",
        };
    }

    /// <summary>Gets the final path of a single file.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string PathOf(FormValues values) => Path.GetFullPath(ExportForm.WithExtension(values.Text(ExportForm.Path), values));

    /// <summary>Replaces characters and names that files cannot have.</summary>
    /// <param name="name">Name of a table or query.</param>
    /// <returns>File name.</returns>
    private static string Safe(string name)
    {
        var stem = ExportFormat.ForPath(name) is null ? name : Data.Files.FileCompression.Stem(name);
        return LocalNames.Safe(stem);
    }

    /// <summary>Compares the chosen columns with all columns.</summary>
    /// <param name="names">All columns.</param>
    /// <param name="chosen">Chosen columns.</param>
    /// <returns>Whether they are the same in the same order.</returns>
    private static bool Matches(string[] names, IReadOnlyList<string> chosen)
    {
        for (var index = 0; index < names.Length; index++)
        {
            if (index >= chosen.Count || names[index] != chosen[index])
            {
                return false;
            }
        }

        return names.Length == chosen.Count;
    }

    /// <summary>Reads the columns of an offer.</summary>
    /// <param name="offer">Rows.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> ColumnsAsync(RowsOffer offer, CancellationToken cancellationToken)
    {
        if (offer.Rows is { Columns.Current: { Length: > 0 } names })
        {
            return Array.ConvertAll(UniqueNames.For(names), static name => new FormChoice(name, null, string.Empty, true));
        }

        if (!TransferSource.IsWhole(offer))
        {
            return [];
        }

        var table = await offer.Session.DescribeAsync(offer.Relation!, cancellationToken).ConfigureAwait(false);
        var choices = new FormChoice[table.Columns.Count];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = new(table.Columns[index].Name, null, table.Columns[index].Type, true);
        }

        return choices;
    }

    /// <summary>Refuses to replace files without permission, before the form closes.</summary>
    /// <param name="paths">Files.</param>
    /// <param name="values">Values of the form.</param>
    /// <returns>Work that completes when the files were checked.</returns>
    /// <exception cref="InputException">A file exists.</exception>
    private static Task CheckAsync(string[] paths, FormValues values)
    {
        foreach (var path in paths)
        {
            if (Directory.Exists(path))
            {
                throw new InputException($"'{path}' is a folder. Enter the name of a file.");
            }

            if (!values.Flag(ExportForm.Replace) && File.Exists(path))
            {
                throw new InputException($"'{Path.GetFileName(path)}' already exists. Select \"Replace existing files\" to overwrite it, or choose another name.");
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>Writes the files in the background and tells where they are.</summary>
    /// <param name="report">Tells what was written.</param>
    /// <param name="shell">Application.</param>
    /// <param name="request">Description and source of the rows.</param>
    /// <param name="files">Files.</param>
    /// <param name="values">Values of the form.</param>
    /// <returns>Completion of the export.</returns>
    private static async Task SaveAsync(FilesReport report, AppShell shell, WorkRequest request, ExportFile[] files, FormValues values)
    {
        var folder = Path.GetDirectoryName(files[0].Path) ?? string.Empty;
        shell.Settings.Update(settings => settings with { TransferFolder = folder });
        var (started, inputs) = (TimeProvider.System.GetTimestamp(), shell.Inputs);
        var (format, options, replaces) = (ExportForm.FormatOf(values), ExportForm.OptionsOf(values), values.Flag(ExportForm.Replace));
        var (succeeded, result) = await shell.Work.RunAsync(
            request,
            (progress, token) => Task.Run(() => ExportRun.SaveAsync(format, options, files, replaces, progress, token), token));
        if (succeeded && result is not null)
        {
            await report.FinishAsync(result, started, inputs);
        }
    }
}
