// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Asks which files of a folder are read like one table.</summary>
internal static class GroupDialog
{
    /// <summary>Field for the way the files are chosen.</summary>
    private const string By = "by";

    /// <summary>Field for a pattern.</summary>
    private const string Pattern = "pattern";

    /// <summary>Field for chosen files.</summary>
    private const string Chosen = "files";

    /// <summary>Field for columns from directory names.</summary>
    private const string Partitions = "partitions";

    /// <summary>Field for a column with the path.</summary>
    private const string FileColumn = "path";

    /// <summary>Field for the name of the entry.</summary>
    private const string Name = "name";

    /// <summary>Most files offered one by one.</summary>
    private const int MaximumChoices = 5000;

    /// <summary>Asks, adds an entry and opens it.</summary>
    /// <param name="target">Folder or a file in it.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var session = (FileSession)target.Source;
        var folder = session.Folder;
        var (succeeded, files) = await target.Shell.Work.RunAsync($"Looking for data files in {session.Name}", token => Task.Run(() => List(folder, token), token));
        if (!succeeded || files is null)
        {
            return;
        }

        if (files.Count == 0)
        {
            await target.Shell.Dialogs.MessageAsync("There are no data files", $"{folder} has no files that can be read as one table.");
            return;
        }

        FileRelation? group = null;
        var spec = new FormSpec("Query files as one table", "Open", Fields(files))
        {
            IsWide = true,
            Text = $"Files of one format in {folder} are read like one table. Columns with the same name are put together, and missing ones stay empty.",
            Submit = async (values, progress, token) =>
            {
                progress.Report(new("Looking for matching files"));
                group = await CreateAsync(folder, values, token).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not null)
        {
            await FileEntries.OpenAsync(target, group!);
        }
    }

    /// <summary>Creates the fields.</summary>
    /// <param name="files">Paths relative to the folder.</param>
    /// <returns>Fields in display order.</returns>
    private static FormField[] Fields(List<string> files)
    {
        var patterns = Suggestions(files);
        var listed = files.GetRange(0, Math.Min(files.Count, MaximumChoices));
        return
        [
            FormField.Choice(By, "Files", new("That match a pattern", Pattern, "New files that match later are included"), new("Chosen from a list", Chosen)) with { Default = Pattern },
            FormField.EditableChoice(Pattern, "Pattern", FormChoice.From([.. patterns])) with
            {
                Default = patterns[0],
                Help = "* stands for any part of a name, ? for one character and ** for any folders, such as 2026/**/*.csv.",
                IsVisible = static values => values.Choice<string>(By) == Pattern,
                Validate = static values => values.Choice<string>(By) == Pattern && string.IsNullOrWhiteSpace(values.Text(Pattern)) ? "Write a pattern." : null,
            },
            FormField.Columns(Chosen, "Files to read", FormChoice.From([.. listed])) with
            {
                Help = files.Count > MaximumChoices ? $"The first {MaximumChoices:N0} files are listed. Use a pattern for more." : string.Empty,
                IsVisible = static values => values.Choice<string>(By) == Chosen,
                Validate = static values => values.Choice<string>(By) == Chosen && values.Columns(Chosen).Count == 0 ? "Check at least one file." : null,
            },
            FormField.Check(Partitions, "Add a column for each folder with a name like year=2026", files.Exists(static file => file.Contains('=') && FileGroup.Partitions(file).Count != 0)),
            FormField.Check(FileColumn, "Add a column with the path of the file") with { Help = $"The column has the name {GroupOptions.FileColumn}." },
            FormField.Text(Name, "Name of the entry") with { Suggest = Suggest, IsRequired = true },
        ];
    }

    /// <summary>Lists the data files of a folder.</summary>
    /// <param name="folder">Full path.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Paths relative to the folder, with slashes. Workbooks and files of lake tables are left out.</returns>
    private static List<string> List(string folder, CancellationToken cancellationToken)
    {
        var (files, _) = FileGroup.Find("**/*", folder, cancellationToken);
        _ = files.RemoveAll(static file => FileFormats.Kind(file) is FileKind.Excel);
        return files.ConvertAll(file => Relative(folder, file));
    }

    /// <summary>Writes a path relative to a folder.</summary>
    /// <param name="folder">Full path.</param>
    /// <param name="file">Full path of the file.</param>
    /// <returns>Path with slashes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Relative(string folder, string file) => Path.GetRelativePath(folder, file).Replace('\\', '/');

    /// <summary>Suggests patterns for the formats in a folder, starting with the most frequent one.</summary>
    /// <param name="files">Relative paths.</param>
    /// <returns>Patterns.</returns>
    private static List<string> Suggestions(List<string> files)
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var nested = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            var name = Path.GetFileName(file);
            var extension = name[FileCompression.Stem(name).Length..];
            counts[extension] = counts.GetValueOrDefault(extension) + 1;
            if (file.Contains('/'))
            {
                _ = nested.Add(extension);
            }
        }

        var extensions = new List<string>(counts.Keys);
        extensions.Sort((left, right) => counts[right] != counts[left] ? counts[right].CompareTo(counts[left]) : string.CompareOrdinal(left, right));
        return extensions.ConvertAll(extension => nested.Contains(extension) ? $"**/*{extension}" : $"*{extension}");
    }

    /// <summary>Suggests a name for the entry.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>The name.</returns>
    private static string Suggest(FormValues values)
    {
        if (values.Choice<string>(By) == Chosen)
        {
            return values.Columns(Chosen) switch
            {
                [] => "chosen_files",
                [var only] => FileCompression.Stem(Path.GetFileName(only)),
                [var first, ..] => $"{FileCompression.Stem(Path.GetFileName(first))}_and_more",
            };
        }

        var words = values.Text(Pattern).Split(['*', '?', '/', '.', '[', ']', '{', '}', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return words.Length == 0 ? "all_files" : $"all_{SqlName.Simple(string.Join('_', words), Chosen)}";
    }

    /// <summary>Finds the files and combines them.</summary>
    /// <param name="folder">Opened directory.</param>
    /// <param name="values">Values of the form.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InputException">No file matches.</exception>
    private static async Task<FileRelation> CreateAsync(string folder, FormValues values, CancellationToken cancellationToken)
    {
        var options = new GroupOptions { Folder = folder, HasPartitions = values.Flag(Partitions), HasFileColumn = values.Flag(FileColumn) };
        var name = values.Text(Name);
        if (values.Choice<string>(By) == Chosen)
        {
            var chosen = new List<string>(values.Columns(Chosen));
            return await FileGroup.CreateAsync(name, chosen.ConvertAll(file => Path.GetFullPath(file, folder)), options, cancellationToken).ConfigureAwait(false);
        }

        var pattern = values.Text(Pattern).Trim();
        var (files, isListed) = FileGroup.Find(pattern, folder, cancellationToken);
        return files.Count == 0
            ? throw new InputException($"No data file in the folder matches {pattern}.")
            : await FileGroup.CreateAsync(name, files, options with { Pattern = pattern, IsListed = isListed }, cancellationToken).ConfigureAwait(false);
    }
}
