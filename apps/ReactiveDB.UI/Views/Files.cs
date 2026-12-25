// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Chooses local paths with the system file dialogs.</summary>
/// <param name="owner">Control inside the active window.</param>
/// <param name="steps">Keys and clicks of the user, to which the chosen file belongs.</param>
internal sealed class Files(Control owner, UserSteps steps)
{
    /// <summary>Gets or sets the function that asks for one existing file and returns its path, or null when it is canceled. The platform has a dialog for it.</summary>
    internal Func<FilePickerOpenOptions, Task<string?>>? Chooser { get; set; }

    /// <summary>Gets the platform dialogs.</summary>
    private IStorageProvider? Provider => TopLevel.GetTopLevel(owner)?.StorageProvider;

    /// <summary>Chooses an existing database or data file.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="databases">Whether databases and SQL scripts are included.</param>
    /// <returns>The path, or null when canceled.</returns>
    internal async Task<string?> OpenAsync(string title, bool databases)
    {
        List<string> patterns = [.. Patterns(FileFormats.Extensions)];
        if (databases)
        {
            patterns.InsertRange(0, [$"*{SourceFactory.DatabaseExtension}", .. Patterns(SourceFactory.SqliteExtensions), $"*{SqlFile.Extension}"]);
        }

        return await OpenAsync(title, [new FilePickerFileType(databases ? "Databases, data files and SQL scripts" : "Data files") { Patterns = patterns }]);
    }

    /// <summary>Chooses an existing file of certain types.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="types">Type names and extensions with periods. All files can always be shown.</param>
    /// <returns>The path, or null when canceled.</returns>
    internal Task<string?> OpenAsync(string title, IReadOnlyList<(string Name, string[] Extensions)> types)
    {
        var filters = new List<FilePickerFileType>(types.Count);
        foreach (var (name, extensions) in types)
        {
            filters.Add(new(name) { Patterns = [.. Patterns(extensions)] });
        }

        return OpenAsync(title, filters);
    }

    /// <summary>Chooses one or more data files.</summary>
    /// <param name="title">Dialog title.</param>
    /// <returns>Local paths, or an empty list when canceled.</returns>
    internal async Task<IReadOnlyList<string>> OpenSeveralAsync(string title)
    {
        if (Provider is not { } provider)
        {
            return [];
        }

        FilePickerFileType[] filters = [new("Data files") { Patterns = [.. Patterns(FileFormats.Extensions)] }, FilePickerFileTypes.All];
        var paths = new List<string>();
        foreach (var file in await AnswerAsync(provider.OpenFilePickerAsync(new() { Title = title, AllowMultiple = true, FileTypeFilter = filters })))
        {
            if (file.TryGetLocalPath() is { } path)
            {
                paths.Add(path);
            }
        }

        return paths;
    }

    /// <summary>Chooses a directory.</summary>
    /// <param name="title">Dialog title.</param>
    /// <returns>The path, or null when canceled.</returns>
    internal async Task<string?> OpenFolderAsync(string title) =>
        Provider is { } provider && await AnswerAsync(provider.OpenFolderPickerAsync(new() { Title = title })) is [var folder] ? folder.TryGetLocalPath() : null;

    /// <summary>Finds the folder in which browsers store files.</summary>
    /// <returns>Its path, or the folder of the user when there is none.</returns>
    internal async Task<string> DownloadsAsync()
    {
        var known = Provider is { } provider ? await provider.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads) : null;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var path = known?.TryGetLocalPath() ?? Path.Combine(home, "Downloads");
        return await Task.Run(() => Directory.Exists(path)) ? path : home;
    }

    /// <summary>Chooses a destination.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="name">Suggested file name, such as the name of a table or the title of a chart. Characters that a file cannot have are replaced.</param>
    /// <param name="types">Format names and extensions.</param>
    /// <returns>The path with an extension, or null when canceled.</returns>
    internal async Task<string?> SaveAsync(string title, string name, params (string Name, string Extension)[] types)
    {
        var choices = Array.ConvertAll(types, static type => new FilePickerFileType(type.Name) { Patterns = [$"*{type.Extension}"] });
        var extension = types[0].Extension.TrimStart('.');
        var suggestion = name.Length == 0 ? name : LocalNames.Safe(name);
        var options = new FilePickerSaveOptions { Title = title, SuggestedFileName = suggestion, FileTypeChoices = choices, DefaultExtension = extension };
        var file = Provider is { } provider ? await AnswerAsync(provider.SaveFilePickerAsync(options)) : null;
        var path = file?.TryGetLocalPath();
        return path is null || Path.HasExtension(path) ? path : $"{path}{types[0].Extension}";
    }

    /// <summary>Creates wildcard patterns.</summary>
    /// <param name="extensions">Extensions with periods.</param>
    /// <returns>Patterns.</returns>
    private static IEnumerable<string> Patterns(IEnumerable<string> extensions)
    {
        foreach (var extension in extensions)
        {
            yield return $"*{extension}";
        }
    }

    /// <summary>Waits for the answer in a system dialog, which is a step of the user.</summary>
    /// <typeparam name="T">Kind of answer.</typeparam>
    /// <param name="dialog">Open dialog.</param>
    /// <returns>The answer.</returns>
    private async Task<T> AnswerAsync<T>(Task<T> dialog)
    {
        try
        {
            return await dialog;
        }
        finally
        {
            steps.Continue();
        }
    }

    /// <summary>Opens the system dialog.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="filters">File types, to which all files are added.</param>
    /// <returns>The path, or null when canceled.</returns>
    private async Task<string?> OpenAsync(string title, List<FilePickerFileType> filters)
    {
        filters.Add(FilePickerFileTypes.All);
        var options = new FilePickerOpenOptions { Title = title, FileTypeFilter = filters };
        if (Chooser is { } choose)
        {
            return await AnswerAsync(choose(options));
        }

        return Provider is { } provider && await AnswerAsync(provider.OpenFilePickerAsync(options)) is [var file] ? file.TryGetLocalPath() : null;
    }
}
