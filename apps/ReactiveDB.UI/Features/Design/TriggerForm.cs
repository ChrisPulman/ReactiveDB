// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks for a trigger.</summary>
internal static class TriggerForm
{
    /// <summary>Kind of change that starts the trigger.</summary>
    private const string ChangeField = "change";

    /// <summary>Moment of the trigger.</summary>
    private const string MomentField = "moment";

    /// <summary>Problem of a statement that creates no trigger.</summary>
    private const string NoTrigger = "The statement has to start with CREATE TRIGGER.";

    /// <summary>Text of the title and the button for a new trigger.</summary>
    private const string Add = "Add trigger";

    /// <summary>End of the detail of a function that a trigger can run.</summary>
    private const string ReturnsTrigger = " returns trigger";

    /// <summary>Creates the form.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="index">Trigger position.</param>
    /// <returns>The form.</returns>
    internal static PartForm Create(IDataSession session, TableModel table, int index)
    {
        if (index < table.Triggers.Count)
        {
            var trigger = table.Triggers[index];
            var definition = FormField.MultiLine(PartForms.TextField, "Statement", trigger.Definition ?? string.Empty) with
            {
                IsRequired = true,
                Validate = static values => StatementName.Find(values.Text(PartForms.TextField)) is null ? NoTrigger : null,
            };
            return new($"Trigger {trigger.Name}", PartForms.Apply, [definition], (current, values) => Change(current, index, values.Text(PartForms.TextField).Trim())) { IsWide = true };
        }

        var moments = SqlList.Map(TriggerStatement.Moments(session.Dialect, table.Item.Kind is CatalogKind.View), static moment => new FormChoice(Describe(moment), moment));
        List<FormField> fields =
        [
            FormField.Text(PartForms.NameField, "Name") with { IsRequired = true, Placeholder = $"{DesignNames.Simple(table.Item.Name)}_changed" },
            FormField.Choice(MomentField, "Runs", moments),
            FormField.Choice(ChangeField, "Change", new("New rows", "INSERT"), new("Changed rows", "UPDATE"), new("Deleted rows", "DELETE")),
            Body(session, table),
        ];
        const string text = "A trigger runs on its own whenever rows of this table change.";
        return new(Add, Add, fields, (current, values) => Write(session.Dialect, current, values)) { Text = text, IsWide = true };
    }

    /// <summary>Asks for the statements of the trigger.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table or view.</param>
    /// <returns>The field.</returns>
    private static FormField Body(IDataSession session, TableModel table) => session.Dialect == SqlDialects.PostgreSql
        ? FormField.EditableChoice(PartForms.TextField, "Function to run") with
        {
            IsRequired = true,
            Help = "PostgreSQL triggers run a function that returns \"trigger\". Create it first with New function.",
            Load = async (_, token) => Functions(
                session.Dialect,
                await DesignCatalog.ProgramsAsync(session, table.Item, CatalogKind.Routine, token).ConfigureAwait(false)),
        }
        : FormField.MultiLine(PartForms.TextField, "Statements") with
        {
            IsRequired = true,
            Placeholder = "INSERT INTO log (message) VALUES ('changed')",
            Help = session.Dialect == SqlDialects.SqlServer ? "The rows are in the tables inserted and deleted." : "NEW and OLD are the row after and before the change.",
        };

    /// <summary>Lists the functions that a trigger can run. The only one is chosen already.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="routines">Functions of the schema.</param>
    /// <returns>The choices.</returns>
    private static FormChoice[] Functions(ISqlDialect dialect, IReadOnlyList<CatalogItem> routines)
    {
        var functions = DesignEdits.Without(routines, static routine => routine.Detail?.EndsWith(ReturnsTrigger, StringComparison.Ordinal) is not true);
        return SqlList.Map(functions, routine => new FormChoice($"{dialect.Column(routine.Schema ?? string.Empty)}.{dialect.Column(routine.Name)}") { IsChecked = functions.Count == 1 });
    }

    /// <summary>Adds a trigger.</summary>
    /// <param name="dialect">Rules of the source.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The changed table.</returns>
    private static TableModel Write(ISqlDialect dialect, TableModel table, FormValues values)
    {
        var name = values.Text(PartForms.NameField);
        var (moment, change) = (values.Text(MomentField), values.Text(ChangeField));
        var statement = TriggerStatement.Write(dialect, table, name, moment, change, values.Text(PartForms.TextField));
        return table with { Triggers = [.. table.Triggers, new(name, CatalogEntries.Sentence($"{moment} {change}")!, statement)] };
    }

    /// <summary>Changes a trigger.</summary>
    /// <param name="table">Table or view.</param>
    /// <param name="index">Trigger position.</param>
    /// <param name="statement">New statement.</param>
    /// <returns>The changed table, or the same one.</returns>
    /// <exception cref="InputException">The statement does not create a trigger.</exception>
    private static TableModel Change(TableModel table, int index, string statement)
    {
        var trigger = table.Triggers[index];
        if (statement == trigger.Definition?.Trim())
        {
            return table;
        }

        var name = StatementName.Find(statement) ?? throw new InputException(NoTrigger);
        return table with { Triggers = DesignEdits.With(table.Triggers, index, new(name, trigger.Detail, statement)) };
    }

    /// <summary>Describes the moment of a trigger.</summary>
    /// <param name="moment">Moment.</param>
    /// <returns>The text.</returns>
    private static string Describe(string moment) => moment switch
    {
        TriggerStatement.Before => "Before the change",
        TriggerStatement.After => "After the change",
        _ => "Instead of the change",
    };
}
