// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Views.Web;

/// <summary>Lets the user check files of a bucket.</summary>
internal sealed class BucketView : UserControl
{
    /// <summary>Largest height of the list.</summary>
    private const double ListHeight = 260;

    /// <summary>Noun of the listed objects.</summary>
    private const string FileNoun = "file";

    /// <summary>All files.</summary>
    private readonly IReadOnlyList<BucketFile> _files;

    /// <summary>Files that match the search.</summary>
    private readonly AvaloniaList<BucketFile> _shown = [];

    /// <summary>Search box.</summary>
    private readonly TextBox _search = new() { PlaceholderText = "Find a file" };

    /// <summary>Virtualized list.</summary>
    private readonly ListBox _list = new() { MaxHeight = ListHeight, BorderThickness = new(1) };

    /// <summary>Tells how much is checked.</summary>
    private readonly TextBlock _summary = Build.Text(string.Empty);

    /// <summary>Initializes a new instance of the <see cref="BucketView"/> class.</summary>
    /// <param name="files">Files.</param>
    private BucketView(IReadOnlyList<BucketFile> files) => _files = files;

    /// <summary>Gets the listed files.</summary>
    internal IReadOnlyList<BucketFile> Shown => _shown;

    /// <summary>Gets the checked files, also those that the search hides.</summary>
    internal IReadOnlyList<BucketFile> Checked
    {
        get
        {
            var chosen = new List<BucketFile>();
            foreach (var file in _files)
            {
                if (file.IsChecked)
                {
                    chosen.Add(file);
                }
            }

            return chosen;
        }
    }

    /// <summary>Creates the view.</summary>
    /// <param name="listing">Files of the bucket.</param>
    /// <param name="place">Fields for the local folder.</param>
    /// <returns>The view.</returns>
    internal static BucketView Create(BucketListing listing, Control place)
    {
        var view = new BucketView(listing.Files);
        AutomationProperties.SetName(view._search, "Find a file");
        AutomationProperties.SetName(view._list, "Files of the bucket");
        AutomationProperties.SetLiveSetting(view._summary, AutomationLiveSetting.Polite);
        _ = Build.Paint(view._list, BorderBrushProperty, Palette.Border);
        view._list.Classes.Add(AppStyles.Dense);
        view._list.ItemsSource = view._shown;
        view._list.ItemTemplate = new FuncDataTemplate<BucketFile>(static (file, _) => file is null ? new Panel() : BucketRow.Create(file));
        view._list.ContainerPrepared += (_, e) => AutomationProperties.SetName(e.Container, BucketRow.Describe(e.Container.DataContext as BucketFile ?? view._shown[e.Index]));
        view._list.Tapped += view.OnTapped;
        view._list.AddHandler(KeyDownEvent, view.OnKey, RoutingStrategies.Tunnel);
        ListKeys.PassEnter(view._list, view);
        view._search.TextChanged += (_, _) => view.Filter();
        var layout = new StackPanel { Spacing = Build.Gap + Build.Gap };
        layout.Children.Add(Build.Text($"{StatusText.Count(listing.Files.Count, FileNoun)} in {WebAddress.Show(listing.Place.Bucket).TrimEnd('/')}/{listing.Place.Prefix}"));
        foreach (var remark in Remarks(listing))
        {
            layout.Children.Add(Build.Text(remark, Palette.Muted));
        }

        layout.Children.AddRange([
            view._search,
            Build.Row(
                Build.Action("Check all", "Check every listed file", () => view.CheckAll(true)),
                Build.Action("Uncheck all", "Uncheck every listed file", () => view.CheckAll(false))),
            view._list,
            view._summary,
            place,
        ]);
        view.Content = layout;
        view.Filter();
        view.Summarize();
        return view;
    }

    /// <summary>Moves the keyboard to the list.</summary>
    internal void Start()
    {
        if (_shown.Count == 0)
        {
            _ = _search.Focus(NavigationMethod.Tab);
            return;
        }

        _list.SelectedIndex = 0;
        UpdateLayout();
        _ = (_list.ContainerFromIndex(0) ?? _list).Focus(NavigationMethod.Tab);
    }

    /// <summary>Tells what the list does not contain.</summary>
    /// <param name="listing">Files of the bucket.</param>
    /// <returns>Sentences.</returns>
    private static IEnumerable<string> Remarks(BucketListing listing)
    {
        if (listing.IsCut)
        {
            yield return $"There are more files than are listed here. At most {BucketListing.MaximumFiles:N0} files are shown. Go back and enter a folder or another name pattern to see the others.";
        }

        if (listing.Others != 0)
        {
            yield return listing.Others == 1
                ? "1 other file has a format that cannot be opened, so it is not listed."
                : $"{listing.Others:N0} other files have formats that cannot be opened, so they are not listed.";
        }
    }

    /// <summary>Updates a visible row.</summary>
    /// <param name="container">Row.</param>
    private static void Refresh(Control container)
    {
        if (container.DataContext is BucketFile file)
        {
            AutomationProperties.SetName(container, BucketRow.Describe(file));
        }

        container.FindDescendantOfType<BucketRow>()?.Refresh();
    }

    /// <summary>Lists the files whose names contain the search text.</summary>
    private void Filter()
    {
        var text = _search.Text?.Trim() ?? string.Empty;
        var current = _list.SelectedItem;
        var shown = new List<BucketFile>(_files.Count);
        foreach (var file in _files)
        {
            if (file.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
            {
                shown.Add(file);
            }
        }

        _shown.Clear();
        _shown.AddRange(shown);
        _list.SelectedItem = current;
    }

    /// <summary>Checks or unchecks the listed files.</summary>
    /// <param name="value">New state.</param>
    private void CheckAll(bool value)
    {
        foreach (var file in _shown)
        {
            file.IsChecked = value;
        }

        foreach (var container in _list.GetRealizedContainers())
        {
            Refresh(container);
        }

        Summarize();
    }

    /// <summary>Checks or unchecks the clicked file.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Pointer.</param>
    private void OnTapped(object? sender, TappedEventArgs e)
    {
        // A click on the scroll bar or on empty space belongs to no file.
        if ((e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(true) is not null)
        {
            Toggle();
        }
    }

    /// <summary>Checks or unchecks the current file.</summary>
    private void Toggle()
    {
        if (_list.SelectedItem is not BucketFile file)
        {
            return;
        }

        file.IsChecked = !file.IsChecked;
        if (_list.ContainerFromItem(file) is { } container)
        {
            Refresh(container);
        }

        Summarize();
    }

    /// <summary>Tells how many files are checked and how large they are.</summary>
    private void Summarize()
    {
        var chosen = Checked;
        long size = 0;
        foreach (var file in chosen)
        {
            size += file.Length;
        }

        _summary.Text = chosen.Count == 0
            ? "No file is checked. Press Space or click to check one."
            : $"{chosen.Count:N0} of {StatusText.Count(_files.Count, FileNoun)} checked, {StatusText.Size(size)} in total";
    }

    /// <summary>Checks files with the keyboard.</summary>
    /// <param name="sender">List.</param>
    /// <param name="e">Key.</param>
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Space)
        {
            return;
        }

        Toggle();
        e.Handled = true;
    }
}
