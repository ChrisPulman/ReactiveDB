// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes the statement that creates a trigger.</summary>
internal static class TriggerStatement
{
    /// <summary>Moment before a change.</summary>
    internal const string Before = "BEFORE";

    /// <summary>Moment after a change.</summary>
    internal const string After = "AFTER";

    /// <summary>Moment in place of a change.</summary>
    internal const string InsteadOf = "INSTEAD OF";

    /// <summary>Gets the moments that a source has.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="isView">Whether the trigger belongs to a view.</param>
    /// <returns>The moments, usual one first.</returns>
    internal static IReadOnlyList<string> Moments(ISqlDialect dialect, bool isView)
    {
        if (isView)
        {
            return [InsteadOf];
        }

        return dialect == SqlDialects.SqlServer ? [After, InsteadOf] : [After, Before];
    }

    /// <summary>Writes the statement.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="name">Trigger name.</param>
    /// <param name="moment">Moment.</param>
    /// <param name="change">Kind of change.</param>
    /// <param name="body">Statements, or the name of a function on PostgreSQL.</param>
    /// <returns>The statement.</returns>
    internal static string Write(ISqlDialect dialect, TableModel table, string name, string moment, string change, string body)
    {
        var relation = dialect.Relation(table.Item);
        var trigger = dialect.Column(name);
        var text = body.Trim().TrimEnd(';');
        if (dialect == SqlDialects.PostgreSql)
        {
            var function = text.EndsWith(')') ? text : $"{text}()";
            return $"CREATE TRIGGER {trigger} {moment} {change} ON {relation} FOR EACH ROW EXECUTE FUNCTION {function}";
        }

        if (dialect == SqlDialects.SqlServer)
        {
            var schema = table.Item.Schema is { } owner ? $"{dialect.Column(owner)}." : string.Empty;
            return $"CREATE TRIGGER {schema}{trigger} ON {relation} {moment} {change} AS\nBEGIN\n  SET NOCOUNT ON;\n  {text};\nEND";
        }

        var header = $"CREATE TRIGGER {trigger} {moment} {change} ON {relation} FOR EACH ROW";
        return dialect == SqlDialects.Sqlite ? $"{Sqlite(dialect, table, trigger, moment, change)}\nBEGIN\n  {text};\nEND" : $"{header}\nBEGIN\n  {text};\nEND";
    }

    /// <summary>Writes the start of a SQLite trigger, where only the trigger can have a schema.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table.</param>
    /// <param name="trigger">Quoted trigger name.</param>
    /// <param name="moment">Moment.</param>
    /// <param name="change">Kind of change.</param>
    /// <returns>The start of the statement.</returns>
    private static string Sqlite(ISqlDialect dialect, TableModel table, string trigger, string moment, string change) =>
        $"CREATE TRIGGER {trigger} {moment} {change} ON {dialect.Column(table.Item.Name)} FOR EACH ROW";
}
