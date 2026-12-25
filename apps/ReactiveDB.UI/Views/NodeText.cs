// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views;

/// <summary>Describes explorer entries for the screen, tooltips and screen readers.</summary>
internal static class NodeText
{
    /// <summary>Names an entry kind.</summary>
    /// <param name="kind">Entry kind.</param>
    /// <returns>Lowercase noun.</returns>
    internal static string Kind(CatalogKind kind) => kind switch
    {
        CatalogKind.Source => "data source",
        CatalogKind.Schema => "schema",
        CatalogKind.Table => "table",
        CatalogKind.View => "view",
        CatalogKind.Column => "column",
        CatalogKind.Folder => "folder",
        CatalogKind.Key => "key",
        CatalogKind.ForeignKey => "reference",
        CatalogKind.Check => "check",
        CatalogKind.Index => "index",
        CatalogKind.Trigger => "trigger",
        CatalogKind.Sequence => "sequence",
        CatalogKind.Routine => "function",
        CatalogKind.Database => "database",
        _ => "operation",
    };

    /// <summary>Joins the facts beside a name.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Detail and row count.</returns>
    internal static string Detail(ExplorerNode node)
    {
        if (node.Item is not { Rows: { } count, IsEstimate: var isEstimate })
        {
            return node.Detail;
        }

        var rows = isEstimate ? $"about {StatusText.Rows(count)}" : StatusText.Rows(count);
        return node.Detail.Length == 0 ? rows : $"{rows}, {node.Detail}";
    }

    /// <summary>Lists the facts about a column.</summary>
    /// <param name="traits">Facts.</param>
    /// <returns>Text such as "primary key, required", or an empty string.</returns>
    internal static string Traits(ColumnTraits traits)
    {
        var text = new StringBuilder();
        Add(ColumnTraits.PrimaryKey, "primary key");
        Add(ColumnTraits.ForeignKey, "refers to another table");
        Add(ColumnTraits.Unique, "unique");
        Add(ColumnTraits.Required, "required");
        return text.ToString();

        void Add(ColumnTraits trait, string name)
        {
            if ((traits & trait) != 0)
            {
                _ = text.Append(text.Length == 0 ? string.Empty : ", ").Append(name);
            }
        }
    }

    /// <summary>Creates the name that a screen reader speaks.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Text such as "customers, table, 6 columns, collapsed, level 3".</returns>
    internal static string Accessible(ExplorerNode node)
    {
        if (node.Role is not NodeRole.Entry)
        {
            return node.Name;
        }

        var parts = new List<string> { node.Name, Kind(node.Kind) };
        Add(Detail(node));
        Add(node.Context);
        Add(Traits(node.Item?.Traits ?? ColumnTraits.None));
        if (node.Item is { IsReadOnly: true })
        {
            parts.Add("read only");
        }

        if (node.HasChildren)
        {
            parts.Add(node.State.Value switch
            {
                NodeState.Expanded => "expanded",
                NodeState.Loading => "loading",
                NodeState.Failed => "not available",
                _ => "collapsed",
            });
        }

        parts.Add($"level {node.Depth + 1}");
        return string.Join(", ", parts);

        void Add(string text)
        {
            if (text.Length != 0)
            {
                parts.Add(text);
            }
        }
    }

    /// <summary>Creates the tooltip.</summary>
    /// <param name="node">Entry.</param>
    /// <returns>Complete name and facts on separate lines.</returns>
    internal static string Tip(ExplorerNode node)
    {
        var lines = new List<string> { node.Name };
        Add(node.Item is null ? node.Session.Location : Detail(node));
        Add(Traits(node.Item?.Traits ?? ColumnTraits.None));
        Add(node.Context);
        if (node.Item is { IsReadOnly: true })
        {
            lines.Add("Read only");
        }

        return string.Join(Environment.NewLine, lines);

        void Add(string text)
        {
            if (text.Length != 0)
            {
                lines.Add(text);
            }
        }
    }
}
