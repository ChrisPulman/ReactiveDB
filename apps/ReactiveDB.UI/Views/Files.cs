// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>Chooses local paths with the system file dialogs.</summary>
/// <param name="owner">Control inside the active window.</param>
internal sealed class Files(Control owner)
{
    /// <summary>Gets the platform dialogs.</summary>
    private IStorageProvider? Provider => TopLevel.GetTopLevel(owner)?.StorageProvider;

    /// <summary>Chooses an existing database or data file.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="databases">Whether databases are included.</param>
    /// <returns>The path, or null when canceled.</returns>
    internal async Task<string?> OpenAsync(string title, bool databases)
    {
        List<string> patterns = [.. Patterns(FileFormats.Extensions)];
        if (databases)
        {
            patterns.InsertRange(0, [$"*{SourceFactory.DatabaseExtension}", .. Patterns(SourceFactory.SqliteExtensions)]);
        }

        var filter = new FilePickerFileType(databases ? "Databases and data files" : "Data files") { Patterns = patterns };
        var options = new FilePickerOpenOptions { Title = title, FileTypeFilter = [filter, FilePickerFileTypes.All] };
        return Provider is { } provider && await provider.OpenFilePickerAsync(options) is [var file] ? file.TryGetLocalPath() : null;
    }

    /// <summary>Chooses a directory.</summary>
    /// <param name="title">Dialog title.</param>
    /// <returns>The path, or null when canceled.</returns>
    internal async Task<string?> OpenFolderAsync(string title) =>
        Provider is { } provider && await provider.OpenFolderPickerAsync(new() { Title = title }) is [var folder] ? folder.TryGetLocalPath() : null;

    /// <summary>Chooses a destination.</summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="name">Suggested file name without an extension.</param>
    /// <param name="types">Format names and extensions.</param>
    /// <returns>The path with an extension, or null when canceled.</returns>
    internal async Task<string?> SaveAsync(string title, string name, params (string Name, string Extension)[] types)
    {
        var choices = Array.ConvertAll(types, static type => new FilePickerFileType(type.Name) { Patterns = [$"*{type.Extension}"] });
        var extension = types[0].Extension.TrimStart('.');
        var options = new FilePickerSaveOptions { Title = title, SuggestedFileName = name, FileTypeChoices = choices, DefaultExtension = extension };
        var file = Provider is { } provider ? await provider.SaveFilePickerAsync(options) : null;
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
}
