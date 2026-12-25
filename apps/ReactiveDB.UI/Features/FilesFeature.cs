// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Reports;
using ReactiveDB.UI.Features.DataFiles;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Features;

/// <summary>Shows the details of data files and lake tables, and the ways to read them.</summary>
internal static class FilesFeature
{
    /// <summary>Section with the facts about a file.</summary>
    internal const string Details = "details";

    /// <summary>Command that reads files as one table.</summary>
    internal const string QueryFiles = "query-files";

    /// <summary>Command that changes how text is read.</summary>
    internal const string Options = "text-options";

    /// <summary>Command that opens a state of a lake table.</summary>
    internal const string OpenVersion = "open-version";

    /// <summary>Command that compares two states of a lake table.</summary>
    internal const string CompareVersions = "compare-versions";

    /// <summary>Command that reads chosen columns.</summary>
    internal const string ChooseColumns = "choose-columns";

    /// <summary>Command that converts Avro rows.</summary>
    internal const string ReadWithSchema = "read-with-schema";

    /// <summary>Command that tests a value with Bloom filters.</summary>
    internal const string TestValue = "test-value";

    /// <summary>Command that removes an added entry.</summary>
    internal const string RemoveEntry = "remove-entry";

    /// <summary>Command that saves the rows in another format.</summary>
    internal const string SaveAs = "save-as-format";

    /// <summary>Command that reads a file without limits.</summary>
    internal const string ReadAnySize = "read-any-size";

    /// <summary>Position of the section, after the rows.</summary>
    private const int SectionOrder = 15;

    /// <summary>Position after the commands that open a table or an editor.</summary>
    private const int First = 10;

    /// <summary>Buttons of the section.</summary>
    private static readonly DetailsButton[] Buttons =
    [
        new(ReadAnySize),
        new(Options),
        new(OpenVersion),
        new(CompareVersions),
        new(ChooseColumns),
        new(ReadWithSchema),
        new(TestValue, ParquetReport.BloomFilters),
        new(SaveAs),
        new(RemoveEntry),
    ];

    /// <summary>Registers the section and the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var watch = FileWatch.Start(shell);
        shell.TableSections.Add(new(
            Details,
            "Details",
            SectionOrder,
            static target => FileEntries.Relation(target) is not null,
            static context => DetailsSection.Create(context, Buttons, LakeDialogs.OpenAsync)));
        RegisterReading(shell, watch);
        RegisterLake(shell);
        RegisterEntries(shell);
    }

    /// <summary>Registers the commands that change how one file is read.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="watch">Observer of the limits.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterReading(AppShell shell, FileWatch watch) => shell.Commands.Register(
        new AppCommand(Options, "Text options…", CommandGroup.Open, TextOptionsDialog.ShowAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Change the character between fields, the column names, the types, the encoding and other ways to read this text file",
            TitleFor = static target => FileEntries.Relation(target) is { Origin.Kind: FileKind.Json } ? "JSON options…" : "Text options…",
            Applies = static target => FileEntries.Relation(target) is { } relation && (relation.Text is not null || relation.Origin is { Kind: FileKind.Json, Group: null }),
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        },
        new AppCommand(ChooseColumns, "Read only some columns…", CommandGroup.Open, ColumnsDialog.ShowAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Read only some columns, or fields inside a structure, as another entry",
            Applies = static target => FileEntries.Relation(target)?.Origin is { Kind: FileKind.Parquet or FileKind.Orc, Group: null },
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        },
        new AppCommand(ReadWithSchema, "Read with another schema…", CommandGroup.Open, SchemaDialog.ShowAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Rename, leave out or convert the fields of this Avro file, as another entry",
            Applies = static target => FileEntries.Relation(target)?.Origin is { Kind: FileKind.Avro, Group: null },
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        },
        new AppCommand(TestValue, "Test a value…", CommandGroup.Analyze, BloomDialog.ShowAsync)
        {
            Tip = "Ask the Bloom filters of this Parquet file which row groups cannot contain a value",
            Applies = static target => FileEntries.Relation(target)?.Origin is { Kind: FileKind.Parquet, Group: null },
            Requirement = "Select a Parquet file first.",
        },
        new AppCommand(ReadAnySize, "Read without a limit", CommandGroup.Open, watch.AllowAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Read this file although it holds more than its size suggests",
            Applies = watch.IsRefused,
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Registers the commands for lake tables.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterLake(AppShell shell) => shell.Commands.Register(
        new AppCommand(OpenVersion, "Open at a version…", CommandGroup.Open, LakeDialogs.ChooseAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Show the table the way it was at a version, snapshot, branch, tag or time",
            Applies = IsLake,
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        },
        new AppCommand(CompareVersions, "Compare versions…", CommandGroup.Analyze, LakeDialogs.CompareAsync)
        {
            NeedsSource = true,
            Tip = "Find the rows that differ between two versions of this table",
            Applies = IsLake,
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Registers the commands for groups, copies and added entries.</summary>
    /// <param name="shell">Application.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void RegisterEntries(AppShell shell) => shell.Commands.Register(
        new AppCommand(QueryFiles, "Query files as one table…", CommandGroup.Query, GroupDialog.ShowAsync)
        {
            Order = First,
            NeedsSource = true,
            Tip = "Read all files that match a pattern, or files that you choose, like one table",
            Accepts = IsFiles,
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand(SaveAs, "Save as another format…", CommandGroup.Transfer, static target => target.Shell.Commands.RunAsync(CommandIds.Export, target))
        {
            Tip = "Write the rows to a Parquet, CSV, Excel, JSON or other file",
            Applies = static target => FileEntries.Relation(target) is not null && target.Shell.Commands.Find(CommandIds.Export)?.IsReady(target) == true,
            Requirement = "Select a data file first.",
        },
        new AppCommand(RemoveEntry, "Remove from list", CommandGroup.Close, FileEntries.RemoveAsync)
        {
            NeedsSource = true,
            Tip = "Take this entry out of the explorer. The files stay as they are",
            Applies = static target => FileEntries.Relation(target) is { Origin.IsAdded: true },
            Accepts = IsFiles,
            Places = CommandPlaces.RelationMenu,
        });

    /// <summary>Tells whether a target is a lake table.</summary>
    /// <param name="target">Target.</param>
    /// <returns>Whether it is one.</returns>
    private static bool IsLake(CommandTarget target) => FileEntries.Relation(target) is { Origin.IsLake: true };

    /// <summary>Tells whether a source holds data files.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it does.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsFiles(IDataSession session) => session is FileSession;
}
