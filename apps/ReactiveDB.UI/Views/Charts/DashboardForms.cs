// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Describes the dialogs of a dashboard.</summary>
internal static class DashboardForms
{
    /// <summary>Field with the name of a dashboard.</summary>
    internal const string NameField = "dashboard";

    /// <summary>Usual width and height of charts and grids.</summary>
    private const int LargeSize = 2;

    /// <summary>Field with the title.</summary>
    private const string TitleField = "title";

    /// <summary>Field with the source.</summary>
    private const string SourceField = "source";

    /// <summary>Field with an open editor.</summary>
    private const string FromField = "from";

    /// <summary>Field with the query.</summary>
    private const string SqlField = "sql";

    /// <summary>Field with the kind.</summary>
    private const string KindField = "kind";

    /// <summary>Field with the time between two runs.</summary>
    private const string SecondsField = "seconds";

    /// <summary>Describes the dialog of a tile.</summary>
    /// <param name="title">Title of the dialog.</param>
    /// <param name="action">Text of its button.</param>
    /// <param name="tile">Present settings.</param>
    /// <param name="sources">Open sources.</param>
    /// <param name="statements">Statements of open editors with their titles.</param>
    /// <param name="dashboards">Names of the dashboards when the user can choose one, otherwise an empty list.</param>
    /// <returns>The dialog.</returns>
    internal static FormSpec Tile(
        string title,
        string action,
        DashboardTile tile,
        IReadOnlyList<IDataSession> sources,
        IReadOnlyList<(string Name, string Sql)> statements,
        IReadOnlyList<string> dashboards)
    {
        var fields = new List<FormField>();
        if (dashboards.Count != 0)
        {
            fields.Add(FormField.EditableChoice(NameField, "Dashboard", FormChoice.From([.. dashboards])) with
            {
                Default = dashboards[0],
                IsRequired = true,
                Validate = NameProblem,
                Help = "Type a new name to create a dashboard.",
            });
        }

        fields.Add(FormField.Text(TitleField, "Title", tile.Title) with { IsRequired = true });
        fields.Add(FormField.Choice(SourceField, "Source", Sources(tile, sources)) with { Default = tile.Source });
        if (statements.Count != 0)
        {
            var choices = new List<FormChoice> { new("Write the query below", tile.Sql) };
            foreach (var (name, sql) in statements)
            {
                choices.Add(new(name, sql));
            }

            fields.Add(FormField.Choice(FromField, "Start with", [.. choices]) with { Default = tile.Sql });
        }

        fields.Add(FormField.MultiLine(SqlField, "Query", tile.Sql) with
        {
            IsRequired = true,
            Validate = values => TileQuery.Problem(Find(values.Choice<TileSource>(SourceField), sources), values.Text(SqlField)),
            Suggest = statements.Count == 0 ? null : static values => values.Text(FromField),
            Help = "Enter one read-only query. For a shared database, enter the name of a live query. A number tile shows the last row and uses earlier rows for its trend.",
        });
        FormChoice[] kinds = [new("Number with trend", TileKind.Number), new("Chart", TileKind.Chart), new("Table", TileKind.Table)];
        fields.Add(FormField.Choice(KindField, "Show as", kinds) with { Default = tile.Kind });
        fields.Add(FormField.Number(SecondsField, "Refresh every (seconds)", tile.Seconds) with
        {
            IsWhole = true,
            IsRequired = true,
            Minimum = DashboardTile.FewestSeconds,
            Maximum = DashboardTile.MostSeconds,
            IsVisible = values => Find(values.Choice<TileSource>(SourceField), sources) is not ({ Changes: not null } or LinkSession { SupportsLiveQueries: true }),
            Help = "A tile with a slow query waits longer.",
        });
        return new(title, action, [.. fields]) { IsWide = true, Text = "ReactiveDB databases and live shared queries update on commit. Other sources use a refresh interval." };
    }

    /// <summary>Reads the settings of a tile from a dialog.</summary>
    /// <param name="tile">Earlier settings.</param>
    /// <param name="values">Values of the dialog.</param>
    /// <returns>The changed tile.</returns>
    internal static DashboardTile Read(DashboardTile tile, FormValues values)
    {
        var kind = values.Choice<TileKind>(KindField);
        var sql = values.Text(SqlField).Trim();
        var changed = tile with
        {
            Title = values.Text(TitleField).Trim(),
            Source = values.Choice<TileSource>(SourceField) ?? tile.Source,
            Sql = sql,
            Kind = kind,
            Seconds = (int)values.Whole(SecondsField, tile.Seconds),
            Chart = kind is TileKind.Chart && sql == tile.Sql ? tile.Chart : null,
        };
        return kind == tile.Kind && tile.Sql.Length != 0 ? changed : changed.Resize(Size(kind), Size(kind));
    }

    /// <summary>Returns the usual width and height of a kind.</summary>
    /// <param name="kind">Kind.</param>
    /// <returns>Number of cells.</returns>
    internal static int Size(TileKind kind) => kind is TileKind.Number ? 1 : LargeSize;

    /// <summary>Describes the dialog for the name of a dashboard.</summary>
    /// <param name="title">Title of the dialog.</param>
    /// <param name="action">Text of its button.</param>
    /// <param name="name">Present name.</param>
    /// <param name="store">Known dashboards.</param>
    /// <returns>The dialog.</returns>
    internal static FormSpec Name(string title, string action, string name, DashboardStore store)
    {
        var field = FormField.Text(NameField, "Name", name) with { IsRequired = true, Validate = values => NameProblem(values) ?? Used(values.Text(NameField).Trim()) };
        return new(title, action, [field]);

        string? Used(string text) => store.Contains(text) && !text.Equals(name, StringComparison.OrdinalIgnoreCase) ? "Another dashboard has this name." : null;
    }

    /// <summary>Finds the open source of a tile.</summary>
    /// <param name="source">Source of the tile.</param>
    /// <param name="sources">Open sources.</param>
    /// <returns>The source, or null.</returns>
    private static IDataSession? Find(TileSource? source, IReadOnlyList<IDataSession> sources)
    {
        foreach (var session in sources)
        {
            if (source?.Fits(session) == true)
            {
                return session;
            }
        }

        return null;
    }

    /// <summary>Lists the sources to choose from.</summary>
    /// <param name="tile">Tile, whose source can be closed.</param>
    /// <param name="sources">Open sources.</param>
    /// <returns>The choices.</returns>
    private static FormChoice[] Sources(DashboardTile tile, IReadOnlyList<IDataSession> sources)
    {
        var choices = new List<FormChoice>();
        foreach (var session in sources)
        {
            var source = TileSource.Of(session);
            choices.Add(new(session.Name, source, session.Adapter));
        }

        if (!choices.Exists(choice => tile.Source.Equals(choice.Value)))
        {
            choices.Add(new(tile.Source.Name, tile.Source, "not open"));
        }

        return [.. choices];
    }

    /// <summary>Checks the name of a dashboard.</summary>
    /// <param name="values">Values of the dialog.</param>
    /// <returns>A problem, or null.</returns>
    private static string? NameProblem(FormValues values) => values.Text(NameField).Trim().Length > Dashboard.LongestName ? $"Use at most {Dashboard.LongestName} characters." : null;
}
