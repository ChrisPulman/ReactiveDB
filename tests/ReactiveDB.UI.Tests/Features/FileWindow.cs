// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using Avalonia.Controls;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data.Files;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.DataFiles;

namespace ReactiveDB.UI.Tests.Features;

/// <summary>Opens data files in the interface.</summary>
internal static class FileWindow
{
    /// <summary>Delta Lake table in the sample folder.</summary>
    internal const string Lake = "orders";

    /// <summary>Text file in the sample folder.</summary>
    internal const string Text = "people.csv";

    /// <summary>Contents of the text file.</summary>
    private const string People = "id;name;city\n1;Ann;Rome\n2;Bo;Oslo\n3;\"Cy; Jr\";Lima\n";

    /// <summary>Writes one file of every format.</summary>
    /// <param name="directory">Empty directory.</param>
    /// <returns>Completion of the files.</returns>
    internal static async Task WriteAsync(TemporaryDirectory directory)
    {
        await LakeTables.WriteDeltaAsync(directory.File(Lake));
        await LakeTables.WriteIcebergAsync(directory.File("sales"));
        await SampleFiles.WriteBloomAsync(directory.File("bloom.parquet"));
        await SampleFiles.WriteParquetAsync(directory.File("nested.parquet"));
        await SampleFiles.WriteOrcAsync(directory.File("nested.orc"));
        await SampleFiles.WriteAvroAsync(directory.File("events.avro"));
        await File.WriteAllTextAsync(directory.File(Text), People, Encoding.UTF8);
        foreach (var month in (string[])["01", "02"])
        {
            var folder = directory.File($"month={month}");
            _ = Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "part.csv"), $"id,amount\n1,1{month}\n2,2{month}\n", Encoding.UTF8);
        }
    }

    /// <summary>Opens a path.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="path">File or directory.</param>
    /// <returns>The source.</returns>
    internal static async Task<FileSession> OpenAsync(MainView view, string path)
    {
        var session = (FileSession)(await view.Shell.Sources.OpenPathAsync(path))!;
        await Interface.UntilAsync(() => view.Shell.Explorer.Nodes.Count > 1);
        return session;
    }

    /// <summary>Finds a listed entry.</summary>
    /// <param name="session">Source.</param>
    /// <param name="name">Name.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InvalidOperationException">The source does not list it.</exception>
    internal static async Task<CatalogItem> ItemAsync(FileSession session, string name)
    {
        var names = new List<string>();
        await foreach (var folder in session.BrowseAsync(null, CancellationToken.None))
        {
            if (folder.Name == name)
            {
                return folder;
            }

            names.Add(folder.Name);
            if (folder.IsRelation)
            {
                continue;
            }

            await foreach (var item in session.BrowseAsync(folder, CancellationToken.None))
            {
                if (item.Name == name)
                {
                    return item;
                }

                names.Add(item.Name);
            }
        }

        throw new InvalidOperationException($"{name} is not one of {string.Join(", ", names)}.");
    }

    /// <summary>Opens the details of an entry and waits for them.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="name">Entry.</param>
    /// <returns>The section.</returns>
    internal static async Task<DetailsSection> DetailsAsync(MainView view, FileSession session, string name)
    {
        var page = view.Shell.OpenTable(session, await ItemAsync(session, name), FilesFeature.Details)!;
        var section = (DetailsSection)page.Current!;
        await Interface.UntilAsync(() => !section.IsLoading && section.Current.Length != 0);
        return section;
    }

    /// <summary>Waits for a dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The dialog.</returns>
    internal static async Task<DialogLayer> DialogAsync(MainView view)
    {
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        return Interface.Find<DialogLayer>(view);
    }

    /// <summary>Finds an input of a dialog by its label.</summary>
    /// <typeparam name="T">Control type.</typeparam>
    /// <param name="root">Search root.</param>
    /// <param name="label">Label.</param>
    /// <returns>The visible control.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static T Input<T>(Control root, string label)
        where T : Control => Interface.Find<T>(root, control => Avalonia.Automation.AutomationProperties.GetName(control) == label && control.IsEffectivelyVisible);

    /// <summary>Runs a command for an entry without waiting for its dialog.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="id">Command.</param>
    /// <param name="session">Source.</param>
    /// <param name="name">Entry.</param>
    /// <returns>The running command.</returns>
    internal static async Task<Task> StartAsync(MainView view, string id, FileSession session, string name)
    {
        var target = new CommandTarget(view.Shell, session, await ItemAsync(session, name));
        return view.Shell.Commands.RunAsync(id, target);
    }

    /// <summary>Reads the text of a grid row.</summary>
    /// <param name="section">Section.</param>
    /// <param name="row">Row.</param>
    /// <returns>Values separated with bars.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Row(DetailsSection section, int row) =>
        string.Join('|', Array.ConvertAll(((ReactiveDB.UI.Data.Results.RowList)section.Grid.Source!).Row(row) ?? [], CellText.Format));

    /// <summary>Tells whether a control is inside another one.</summary>
    /// <param name="root">Outer control.</param>
    /// <param name="control">Inner control.</param>
    /// <returns>Whether it is.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Holds(Control root, Control? control) => control is not null && root.IsVisualAncestorOf(control);
}
