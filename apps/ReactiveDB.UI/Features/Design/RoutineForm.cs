// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates and changes functions and procedures.</summary>
internal static class RoutineForm
{
    /// <summary>Names and types of the parameters.</summary>
    private const string ParametersField = "parameters";

    /// <summary>Whether a ReactiveDB function returns rows.</summary>
    private const string RowsField = "rows";

    /// <summary>Expression, query or whole statement.</summary>
    private const string BodyField = "body";

    /// <summary>Function, procedure or trigger function.</summary>
    private const string KindField = "kind";

    /// <summary>What a stored ReactiveDB function does not tell.</summary>
    private const string MissingDefaults = "The database does not list default values of parameters. Add them again, for example rate := 0.2. Views that use the function keep its old text.";

    /// <summary>Name of the example statement before a name is typed.</summary>
    private const string Example = "add_tax";

    /// <summary>Asks for a new function or procedure.</summary>
    /// <param name="target">Selected source and entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var (_, place) = await shell.Work.RunAsync("Reading the schemas", token => DesignPlace.ReadAsync(session, target.Item, token));
        if (place is null)
        {
            return;
        }

        var fields = PlaceFields.Create(place);
        var isNative = session is NativeSession;
        fields.AddRange(isNative ? NativeFields(new([], string.Empty)) : ServerFields(session, place));
        var form = new ObjectForm(session, "New function", "Create function", fields, Write)
        {
            Text = isNative ? "A function is a named expression or query that you can use in every query of this database." : string.Empty,
            IsWide = true,
            After = Item,
            Done = static values => $"Created {values.Text(PlaceFields.NameField)}.",
        };
        await ObjectPage.OpenNewAsync(shell, session, await form.ShowAsync(shell));

        CatalogItem Item(FormValues values) => PlaceFields.Read(place, CatalogKind.Routine, values) with { Detail = values.Text(KindField) is RoutineText.Procedure ? RoutineText.Procedure : null };

        IReadOnlyList<DesignStep> Write(FormValues values) =>
            session.Dialect.Create(isNative ? Native(Item(values), values) : new(Item(values)) { Definition = values.Text(BodyField) });
    }

    /// <summary>Asks for another text of a function or procedure.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Function or procedure.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ChangeAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        var (_, details) = await shell.Work.RunAsync($"Reading {item.Name}", token => session.Catalog!.RoutineAsync(item, token).AsTask());
        if (details is null)
        {
            return;
        }

        var kind = DesignText.Kind(item);
        var form = session is NativeSession ? ChangeNative(session, item, details) : ChangeServer(session, item, details);
        if (form is null)
        {
            const string text = "Its text cannot be changed in a form. Open its definition, change it in the editor, and run it there.";
            await shell.Dialogs.MessageAsync($"Change {kind} {item.Name}", details.Definition is null ? details.Note ?? text : text);
            return;
        }

        _ = await form.ShowAsync(shell);
    }

    /// <summary>Creates the form for a stored ReactiveDB function.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Function.</param>
    /// <param name="details">Its parameters and text.</param>
    /// <returns>The form, or null when the function has several forms.</returns>
    private static ObjectForm? ChangeNative(IDataSession session, CatalogItem item, RoutineDetails details)
    {
        if (RoutineText.Read(details) is not { } stored)
        {
            return null;
        }

        var before = new SchemaObject(item) { Routine = stored };
        return new(session, $"Change function {item.Name}", "Change function", NativeFields(stored), values => session.Dialect.Alter(before, Native(item, values)))
        {
            Text = details.Note is null ? string.Empty : MissingDefaults,
            IsWide = true,
            Before = item,
            Done = _ => $"Changed {item.Name}.",
        };
    }

    /// <summary>Makes sure that a changed statement still belongs to the function. Another name would create a second one.</summary>
    /// <param name="item">Function or procedure.</param>
    /// <param name="statement">Statement.</param>
    /// <returns>The statement.</returns>
    /// <exception cref="InputException">The statement has another name.</exception>
    private static string Kept(CatalogItem item, string statement) => StatementName.Find(statement) is { } name && !name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)
        ? throw new InputException($"The statement has to keep the name {item.Name}. Use Rename to change it.")
        : statement;

    /// <summary>Creates the form for a stored function of a server.</summary>
    /// <param name="session">Source.</param>
    /// <param name="item">Function or procedure.</param>
    /// <param name="details">Its text.</param>
    /// <returns>The form, or null when the server does not show the text.</returns>
    private static ObjectForm? ChangeServer(IDataSession session, CatalogItem item, RoutineDetails details)
    {
        if (details.Definition is not { } definition)
        {
            return null;
        }

        var kind = DesignText.Kind(item);
        var before = new SchemaObject(item) { Definition = definition };
        IReadOnlyList<DesignStep> Write(FormValues values) => session.Dialect.Alter(before, before with { Definition = Kept(item, values.Text(BodyField)) });
        return new(session, $"Change {kind} {item.Name}", $"Change {kind}", [Statement(definition)], Write)
        {
            Text = $"The statement has to keep the name of the {kind}.",
            IsWide = true,
            Before = item,
            Done = _ => $"Changed {item.Name}.",
        };
    }

    /// <summary>Creates the questions for a ReactiveDB function.</summary>
    /// <param name="routine">Current function.</param>
    /// <returns>The fields.</returns>
    private static FormField[] NativeFields(RoutineModel routine) =>
    [
        FormField.Text(ParametersField, "Parameters (optional)", RoutineText.Write(routine.Parameters)) with
        {
            Placeholder = "price DECIMAL, rate := 0.2",
            Help = "Names with optional types and default values, separated by commas.",
        },
        FormField.Choice(RowsField, "Result", new("One value", false), new("Rows and columns", true)) with { Default = routine.ReturnsRows },
        FormField.MultiLine(BodyField, "Expression or query", routine.Body) with
        {
            IsRequired = true,
            Placeholder = "price * (1 + rate)",
            Help = "One value needs an expression. Rows need a query, such as SELECT * FROM orders WHERE total > minimum.",
        },
    ];

    /// <summary>Creates the questions for a function of a server.</summary>
    /// <param name="session">Source.</param>
    /// <param name="place">Where the function can be created.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> ServerFields(IDataSession session, DesignPlace place)
    {
        var kinds = new List<FormChoice> { new("Function: returns a value", RoutineText.Function), new("Procedure: runs statements", RoutineText.Procedure) };
        if (session.Dialect == SqlDialects.PostgreSql)
        {
            kinds.Add(new("Function for a trigger", RoutineText.Trigger));
        }

        return
        [
            FormField.Choice(KindField, "Kind", [.. kinds]),
            Statement(string.Empty) with { Suggest = values => RoutineText.Template(session.Dialect, Named(values), values.Text(KindField)), Help = "Start with this example and change it." },
        ];

        CatalogItem Named(FormValues values)
        {
            var item = PlaceFields.Read(place, CatalogKind.Routine, values);
            return item.Name.Length == 0 ? item with { Name = Example } : item;
        }
    }

    /// <summary>Asks for a whole statement.</summary>
    /// <param name="text">Current statement.</param>
    /// <returns>The field.</returns>
    private static FormField Statement(string text) => FormField.MultiLine(BodyField, "Statement", text) with { IsRequired = true };

    /// <summary>Reads a ReactiveDB function.</summary>
    /// <param name="item">Function.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The function.</returns>
    private static SchemaObject Native(CatalogItem item, FormValues values) =>
        new(item) { Routine = new(RoutineText.Parameters(values.Text(ParametersField)), values.Text(BodyField).Trim().TrimEnd(';'), values.Flag(RowsField)) };
}
