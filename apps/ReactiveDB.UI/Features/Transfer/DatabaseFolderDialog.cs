// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Features.Web;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Writes a whole ReactiveDB database as a folder and reads such a folder.</summary>
internal static class DatabaseFolderDialog
{
    /// <summary>Field with the folder that receives or holds the exported one.</summary>
    private const string Folder = "folder";

    /// <summary>Field with the name of the new folder.</summary>
    private const string Name = "name";

    /// <summary>Field with the format.</summary>
    private const string Format = "format";

    /// <summary>Field with the destination of an import.</summary>
    private const string Into = "into";

    /// <summary>Field with the file of a new database.</summary>
    private const string NewFile = "file";

    /// <summary>Names in a message.</summary>
    private const int ShownNames = 5;

    /// <summary>Writes a database.</summary>
    /// <param name="target">Database.</param>
    /// <param name="report">Tells what was written.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task ExportAsync(CommandTarget target, FilesReport report)
    {
        var (shell, session) = (target.Shell, (NativeSession)target.Source);
        var (succeeded, limits) = await shell.Work.RunAsync($"Reading {session.Name}", token => Task.Run(() => DatabaseFolder.LimitsAsync(session, token), token));
        if (!succeeded || limits is null)
        {
            return;
        }

        var name = $"{Path.GetFileNameWithoutExtension(session.Name)} {TimeProvider.System.GetLocalNow():yyyy-MM-dd}";
        FormField[] fields =
        [
            FormField.Folder(Folder, "Create the folder in") with
            {
                IsRequired = true,
                Default = ExportForm.Folder(shell, session),
                Validate = static values => ExportForm.CheckPath(values.Text(Folder)),
            },
            FormField.Text(Name, "Name of the new folder", name) with { IsRequired = true, Validate = CheckName },
            FormField.Choice(
                Format,
                "Format of the rows",
                new("JSON (keeps every type)", DatabaseFolder.Json),
                new("CSV", DatabaseFolder.Csv),
                new("Parquet", DatabaseFolder.Parquet)) with
            {
                Validate = values => Refusal(limits, values.Text(Format)),
            },
        ];
        var form = new FormSpec($"Export {session.Name} as a folder", "Export", fields)
        {
            Text = Describe(limits),
            Submit = static (values, _, _) => Path.Exists(FolderPlace.Of(PathOf(values)).Path) ? throw new InputException("This folder exists already. Choose another name.") : Task.CompletedTask,
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var path = PathOf(values);
        shell.Settings.Update(settings => settings with { TransferFolder = values.Text(Folder) });
        var (started, inputs) = (TimeProvider.System.GetTimestamp(), shell.Inputs);
        var (isWritten, rows) = await shell.Work.RunAsync(
            new($"Exporting {session.Name}", session) { Loss = WorkRequest.Repeat },
            (_, token) => Task.Run(() => DatabaseFolder.ExportAsync(session, path, values.Text(Format), token), token));
        if (isWritten)
        {
            await report.FinishAsync(new([path], rows, await Task.Run(() => SizeOf(path)), []), started, inputs);
        }
    }

    /// <summary>Reads a folder into a new database or an open one.</summary>
    /// <param name="target">Selected source, or no source.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task ImportAsync(CommandTarget target)
    {
        var shell = target.Shell;
        var choices = new List<FormChoice> { new("A new database file", NewFile) };
        foreach (var source in shell.Sources.Items)
        {
            if (source is NativeSession { CanImport: true })
            {
                choices.Insert(ReferenceEquals(source, target.Session) ? 1 : choices.Count, new($"{source.Name}, beside its tables", source));
            }
        }

        FormField[] fields =
        [
            FormField.Folder(Folder, "Folder with the exported database") with { IsRequired = true },
            FormField.Choice(Into, "Import into", [.. choices]),
            FormField.SaveFile(NewFile, "New database", ("ReactiveDB database", [SourceFactory.DatabaseExtension])) with
            {
                IsRequired = true,
                DependsOn = [Folder],
                Suggest = static values => values.Text(Folder) is { Length: > 0 } folder
                    ? $"{Path.TrimEndingDirectorySeparator(folder)}{SourceFactory.DatabaseExtension}"
                    : string.Empty,
                IsVisible = static values => values.Text(Into) == NewFile,
                Validate = static values => ExportForm.CheckPath(values.Text(NewFile)),
            },
        ];
        var path = string.Empty;
        var form = new FormSpec("Import a database folder", "Import", fields)
        {
            Text = "The folder must hold the files that \"Export database as a folder\" wrote.",
            Submit = async (values, _, token) => path = await CheckAsync(values, token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var folder = values.Text(Folder);
        if (values.Choice<NativeSession>(Into) is { } existing)
        {
            var (succeeded, rows) = await shell.Work.RunAsync(
                new($"Importing {Path.GetFileName(folder)}", existing) { Loss = "Nothing is imported." },
                (_, token) => Task.Run(() => DatabaseFolder.ImportAsync(existing, folder, token), token));
            if (succeeded)
            {
                await shell.RefreshAsync(existing);
                shell.Work.Report($"Imported {StatusText.Rows(rows)} into {existing.Name}");
            }

            return;
        }

        _ = await shell.Sources.OpenAsync(
            new WorkRequest($"Importing {Path.GetFileName(folder)}") { Loss = "The new database is not created." },
            token => Task.Run(() => DatabaseFolder.CreateAsync(path, folder, token), token),
            new(string.Empty, path));
    }

    /// <summary>Gets the path of the new folder.</summary>
    /// <param name="values">Input.</param>
    /// <returns>Full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string PathOf(FormValues values) => Path.GetFullPath(Path.Combine(values.Text(Folder), values.Text(Name).Trim()));

    /// <summary>Checks the name of the new folder.</summary>
    /// <param name="values">Input.</param>
    /// <returns>Problem, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? CheckName(FormValues values) => WebFields.CheckName(values.Text(Name).Trim());

    /// <summary>Tells why a format does not suit the database.</summary>
    /// <param name="limits">Limits of the database.</param>
    /// <param name="format">Format.</param>
    /// <returns>Problem, or null.</returns>
    private static string? Refusal(FolderLimits limits, string format)
    {
        if (OperatingSystem.IsWindows() && limits.Reserved.Count != 0)
        {
            return $"Windows cannot store files with the names of these tables: {Shorten(limits.Reserved)}. Rename them first.";
        }

        var columns = format switch
        {
            DatabaseFolder.Csv => limits.NotCsv,
            DatabaseFolder.Parquet => limits.NotParquet,
            _ => [],
        };
        return columns.Count == 0 ? null : $"This format cannot store {Shorten(columns)}. Choose JSON.";
    }

    /// <summary>Describes what the folder will hold.</summary>
    /// <param name="limits">Limits of the database.</param>
    /// <returns>Text.</returns>
    private static string Describe(FolderLimits limits)
    {
        const string contents = "The folder receives one file for each table, and the definitions of the tables, views, indexes and sequences.";
        return limits.Macros.Count == 0
            ? contents
            : $"{contents} It cannot hold macros. These macros stay behind: {Shorten(limits.Macros)}.";
    }

    /// <summary>Joins the first names of a list.</summary>
    /// <param name="names">Names.</param>
    /// <returns>Text.</returns>
    private static string Shorten(IReadOnlyList<string> names)
    {
        var shown = new List<string>(names);
        return shown.Count <= ShownNames ? string.Join(", ", shown) : $"{string.Join(", ", shown.GetRange(0, ShownNames))} and {shown.Count - ShownNames:N0} more";
    }

    /// <summary>Adds the sizes of the written files.</summary>
    /// <param name="path">Folder.</param>
    /// <returns>Bytes.</returns>
    private static long SizeOf(string path)
    {
        var bytes = 0L;
        foreach (var file in new DirectoryInfo(path).EnumerateFiles())
        {
            bytes += file.Length;
        }

        return bytes;
    }

    /// <summary>Checks the folder and the file before the work starts.</summary>
    /// <param name="values">Input.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Full path of the new file with its extension, or an empty string for an open database.</returns>
    /// <exception cref="InputException">Something has to be corrected.</exception>
    private static async Task<string> CheckAsync(FormValues values, CancellationToken cancellationToken)
    {
        if (values.Choice<NativeSession>(Into) is { } session)
        {
            _ = await DatabaseFolder.CheckAsync(session, values.Text(Folder), cancellationToken).ConfigureAwait(false);
            return string.Empty;
        }

        var path = Sources.NewFile.Checked(values.Text(NewFile), SourceFactory.DatabaseExtension);
        _ = await DatabaseFolder.ReadAsync(values.Text(Folder), cancellationToken).ConfigureAwait(false);
        return path;
    }
}
