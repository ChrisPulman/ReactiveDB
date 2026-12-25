// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Media;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Lists what a person can do without SQL, with a description and a search.</summary>
internal static class GuideList
{
    /// <summary>Largest width of the list, so that the texts stay easy to read.</summary>
    private const double LargestWidth = 860;

    /// <summary>Space between the parts of a row.</summary>
    private const double RowGap = 12;

    /// <summary>Space above and below a row.</summary>
    private const double RowSpace = 3;

    /// <summary>Points of an entry whose other texts contain every searched word. Exact titles have more.</summary>
    private const int WordScore = 20;

    /// <summary>Space around the page.</summary>
    private static readonly Avalonia.Thickness Margin = new(16, 14, 16, 8);

    /// <summary>Creates the list.</summary>
    /// <param name="entries">Reads the entries in display order.</param>
    /// <returns>The control.</returns>
    internal static SearchList Create(Func<IReadOnlyList<GuideEntry>> entries)
    {
        var list = SearchList.Create(
            "What do you want to do?",
            "Guided tasks",
            static item => ((GuideEntry)item).Key,
            static item => CreateRow((GuideEntry)item),
            pattern => Find(entries(), pattern),
            static item => ((GuideEntry)item).Open());
        list.MaxWidth = LargestWidth;
        list.Margin = Margin;
        list.KeyDown += (_, e) =>
        {
            if (Gestures.IsDelete(e.Key) && e.Source is not TextBox && list.Selected is GuideEntry { Delete: { } delete })
            {
                e.Handled = true;
                delete();
            }
        };
        return list;
    }

    /// <summary>Creates the row of an entry.</summary>
    /// <param name="entry">Entry.</param>
    /// <returns>The row.</returns>
    private static DockPanel CreateRow(GuideEntry entry)
    {
        var row = new DockPanel { HorizontalSpacing = RowGap, Margin = new(0, RowSpace, RowGap, RowSpace) };
        var icon = Build.Icon(entry.Icon, Palette.Accent);
        icon.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        row.Children.Add(Build.Docked(icon, Dock.Left));
        if (entry.Delete is { } delete)
        {
            row.Children.Add(Build.Docked(Build.IconAction(Icons.Close, $"Delete the question {entry.Title} (Delete)", delete), Dock.Right));
        }

        var group = Build.Label(entry.Group, Palette.Muted);
        group.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        row.Children.Add(Build.Docked(group, Dock.Right));
        var title = Build.Label(entry.Title);
        title.FontWeight = FontWeight.SemiBold;
        var text = Build.Text(entry.Text, Palette.Muted);
        var texts = new StackPanel();
        texts.Children.AddRange([title, text]);
        row.Children.Add(texts);
        return row;
    }

    /// <summary>Finds the entries that match the search, best matches first.</summary>
    /// <param name="entries">Every entry.</param>
    /// <param name="pattern">Searched text.</param>
    /// <returns>The entries.</returns>
    private static IReadOnlyList<GuideEntry> Find(IReadOnlyList<GuideEntry> entries, string pattern)
    {
        if (pattern.Length == 0)
        {
            return entries;
        }

        var matches = new List<(int Score, int Position, GuideEntry Entry)>();
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            var title = FuzzyMatch.Score(pattern, entry.Title);
            if (title > FuzzyMatch.None)
            {
                matches.Add((title, index, entry));
            }
            else if (HasWords(entry, pattern))
            {
                matches.Add((WordScore, index, entry));
            }
        }

        matches.Sort(static (left, right) => left.Score == right.Score ? left.Position.CompareTo(right.Position) : right.Score.CompareTo(left.Score));
        return matches.ConvertAll(static match => match.Entry);
    }

    /// <summary>Reports whether every searched word is part of the texts of an entry.</summary>
    /// <param name="entry">Entry.</param>
    /// <param name="pattern">Searched text.</param>
    /// <returns>Whether it matches.</returns>
    private static bool HasWords(GuideEntry entry, string pattern)
    {
        var text = $"{entry.Title} {entry.Text} {entry.Group} {entry.Words}";
        foreach (var word in pattern.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!text.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return true;
    }
}
