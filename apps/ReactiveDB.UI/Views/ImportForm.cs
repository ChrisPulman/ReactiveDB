// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Views;

/// <summary>Chooses the rows and destination of an import.</summary>
internal sealed class ImportForm : UserControl
{
    /// <summary>Space between fields.</summary>
    private const double FieldGap = 10;

    /// <summary>Tables found in the file.</summary>
    private readonly ComboBox _relation = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };

    /// <summary>New table name.</summary>
    private readonly TextBox _table = new();

    /// <summary>Import progress.</summary>
    private readonly TextBlock _progress = Build.Label("Column types are inferred from the first rows. The table is removed again if the import fails.", Palette.Muted);

    /// <summary>Gets the selected rows.</summary>
    internal CatalogItem Relation { get; private set; } = new(CatalogKind.Table, string.Empty);

    /// <summary>Gets the requested table name.</summary>
    internal string Table => _table.Text?.Trim() ?? string.Empty;

    /// <summary>Creates the form.</summary>
    /// <param name="relations">Tables found in the file.</param>
    /// <returns>The form.</returns>
    internal static ImportForm Create(IReadOnlyList<CatalogItem> relations)
    {
        var form = new ImportForm();
        var names = new List<string>(relations.Count);
        foreach (var relation in relations)
        {
            names.Add(relation.Name);
        }

        form._relation.ItemsSource = names;
        form._relation.SelectionChanged += (_, _) =>
        {
            form.Relation = relations[form._relation.SelectedIndex];
            form._table.Text = SqlName.Simple(Path.GetFileNameWithoutExtension(form.Relation.Name), "imported");
        };
        form._relation.SelectedIndex = 0;
        form._progress.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var fields = new StackPanel { Spacing = FieldGap };
        fields.Children.AddRange([Build.Field("Rows to import", form._relation), Build.Field("New table", form._table), form._progress]);
        form.Content = fields;
        return form;
    }

    /// <summary>Shows progress.</summary>
    /// <param name="rows">Stored rows.</param>
    internal void ShowProgress(long rows) => _progress.Text = $"{rows:N0} rows imported…";
}
