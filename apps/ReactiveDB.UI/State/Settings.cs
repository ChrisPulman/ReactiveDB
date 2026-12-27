// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State;

/// <summary>Preferences kept between runs. Files from earlier versions lack the later values, which then take their defaults.</summary>
/// <param name="Theme">Color theme.</param>
/// <param name="RowLimit">Rows fetched by a query, or zero for all.</param>
/// <param name="AssociateFiles">Whether startup makes this application the default for database files.</param>
/// <param name="Recent">Recently opened sources, newest first.</param>
/// <param name="ConfirmDestructive">Whether statements that remove or overwrite many rows ask first.</param>
/// <param name="RestoreEditors">Whether unsaved editors return when their source is opened again.</param>
/// <param name="ResultMemory">Memory for the rows of open results, in megabytes.</param>
/// <param name="ResultDisk">Temporary disk space for rows that do not fit in memory, in megabytes.</param>
/// <param name="GridTextSize">Text size of result grids.</param>
/// <param name="EditorTextSize">Text size of SQL editors.</param>
/// <param name="Layout">Window size and panel positions.</param>
/// <param name="Editors">Text of unsaved editors.</param>
/// <param name="BackupFolder">Folder of the last backup, or null before the first one.</param>
/// <param name="TransferFolder">Folder of the latest export, or null.</param>
/// <param name="KeepHistory">Whether executed scripts are kept in the query history.</param>
/// <param name="WebFolder">Folder for files from the web, or null before the first one.</param>
/// <param name="AutomaticUpdates">Whether desktop updates are checked automatically.</param>
internal sealed record Settings(
    ThemeChoice Theme,
    int RowLimit,
    bool AssociateFiles,
    IReadOnlyList<RecentSource> Recent,
    bool ConfirmDestructive = true,
    bool RestoreEditors = true,
    int ResultMemory = Settings.DefaultResultMemory,
    int ResultDisk = Settings.DefaultResultDisk,
    double GridTextSize = Settings.DefaultGridTextSize,
    double EditorTextSize = Settings.DefaultEditorTextSize,
    WindowLayout? Layout = null,
    IReadOnlyList<SavedEditor>? Editors = null,
    string? BackupFolder = null,
    string? TransferFolder = null,
    bool KeepHistory = true,
    string? WebFolder = null,
    bool AutomaticUpdates = true)
{
    /// <summary>Rows fetched before the user changes the limit.</summary>
    internal const int DefaultRowLimit = 1000;

    /// <summary>Memory for results before the user changes it, in megabytes.</summary>
    internal const int DefaultResultMemory = 256;

    /// <summary>Temporary disk space before the user changes it, in megabytes.</summary>
    internal const int DefaultResultDisk = 4096;

    /// <summary>Grid text size before the user changes it.</summary>
    internal const double DefaultGridTextSize = 12.5;

    /// <summary>Editor text size before the user changes it.</summary>
    internal const double DefaultEditorTextSize = 13.5;

    /// <summary>Smallest memory limit in megabytes.</summary>
    internal const int SmallestResultMemory = 16;

    /// <summary>Largest memory or disk limit in megabytes.</summary>
    internal const int LargestResultLimit = 1_048_576;

    /// <summary>Smallest readable text.</summary>
    internal const double SmallestTextSize = 9;

    /// <summary>Largest text.</summary>
    internal const double LargestTextSize = 28;

    /// <summary>Recent sources kept.</summary>
    private const int RecentCount = 12;

    /// <summary>Gets the first-run preferences.</summary>
    internal static Settings Default { get; } = new(ThemeChoice.System, DefaultRowLimit, true, []);

    /// <summary>Gets the window layout, using defaults before the first change.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    internal WindowLayout Window => Layout ?? WindowLayout.Default;

    /// <summary>Moves a source to the front of the recent list.</summary>
    /// <param name="source">Opened source.</param>
    /// <returns>Updated preferences.</returns>
    internal Settings WithRecent(RecentSource source)
    {
        var recent = new List<RecentSource>(RecentCount) { source };
        foreach (var item in Recent)
        {
            if (recent.Count < RecentCount && item != source)
            {
                recent.Add(item);
            }
        }

        return this with { Recent = recent };
    }

    /// <summary>Removes a source from the recent list.</summary>
    /// <param name="source">Source to forget.</param>
    /// <returns>Updated preferences.</returns>
    internal Settings WithoutRecent(RecentSource source)
    {
        var recent = new List<RecentSource>(Recent.Count);
        foreach (var item in Recent)
        {
            if (item != source)
            {
                recent.Add(item);
            }
        }

        return this with { Recent = recent };
    }

    /// <summary>Removes the unsaved editors of a source, because another one takes its place.</summary>
    /// <param name="location">Location of the source.</param>
    /// <returns>Updated preferences.</returns>
    internal Settings WithoutEditors(string location)
    {
        var editors = new List<SavedEditor>();
        foreach (var editor in Editors ?? [])
        {
            if (editor.Location != location)
            {
                editors.Add(editor);
            }
        }

        return editors.Count == (Editors?.Count ?? 0) ? this : this with { Editors = editors };
    }

    /// <summary>Replaces values that no form would accept, which only a damaged or edited file contains.</summary>
    /// <returns>Usable preferences.</returns>
    internal Settings Repaired() => this with
    {
        Recent = StoredEntries.Complete(Recent, static item => item is { Adapter: not null, Location.Length: > 0, Database: not null, User: not null, Extra: not null }),
        Editors = Editors is null
            ? null
            : StoredEntries.Complete(Editors, static item => item is { Location: not null, Title: not null, Sql: not null }).ConvertAll(WithUsableOrigin),
        RowLimit = Math.Max(0, RowLimit),
        ResultMemory = ResultMemory <= 0 ? DefaultResultMemory : Math.Clamp(ResultMemory, SmallestResultMemory, LargestResultLimit),
        ResultDisk = Math.Clamp(ResultDisk, 0, LargestResultLimit),
        GridTextSize = Math.Clamp(GridTextSize, SmallestTextSize, LargestTextSize),
        EditorTextSize = Math.Clamp(EditorTextSize, SmallestTextSize, LargestTextSize),
    };

    /// <summary>Forgets an incomplete file or saved query of an editor. Its text stays.</summary>
    /// <param name="editor">Editor.</param>
    /// <returns>Usable editor.</returns>
    private static SavedEditor WithUsableOrigin(SavedEditor editor) => editor with
    {
        File = editor.File is { Path.Length: > 0 } file ? file : null,
        Query = editor.Query is { Name: not null, Folder: not null, Sql: not null, Location: not null, Source: not null, Parameters: not null } query ? query : null,
    };
}
