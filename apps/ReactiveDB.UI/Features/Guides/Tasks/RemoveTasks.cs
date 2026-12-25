// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Tasks that remove rows or give every row a key.</summary>
internal static class RemoveTasks
{
    /// <summary>Value name of the compared columns.</summary>
    private const string Same = "same";

    /// <summary>Value name of the kept row.</summary>
    private const string Keep = "keep";

    /// <summary>Value name of the age.</summary>
    private const string Age = "age";

    /// <summary>Value name of the unit of the age.</summary>
    private const string Unit = "unit";

    /// <summary>Value name of the choice to keep old rows in another table.</summary>
    private const string IsKept = "archive";

    /// <summary>Value name of the other table.</summary>
    private const string Archive = "name";

    /// <summary>Value name of a new column.</summary>
    private const string Column = "column";

    /// <summary>Unit of whole years.</summary>
    private const string Years = "years";

    /// <summary>Unit of whole months.</summary>
    private const string Months = "months";

    /// <summary>Text of the button that removes rows.</summary>
    private const string Delete = "Delete";

    /// <summary>What has happened to removed rows.</summary>
    private const string Deleted = "deleted";

    /// <summary>First age of old rows.</summary>
    private const int FirstAge = 2;

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("remove-duplicates", "Remove duplicates", "Keeps one of the rows that have the same values and deletes the others.", GuideTopic.Changes, DuplicateFields, RemoveDuplicates)
            { Words = "double repeated same unique delete distinct", Changes = true },
        new("remove-old", "Delete or archive old rows", "Deletes rows that are older than some months, and can move them into another table first.", GuideTopic.Changes, OldFields, RemoveOld)
            { Words = "retention cleanup purge history archive move", Changes = true },
        new("add-key", "Number the rows of a table", "Adds a column that numbers the rows itself, so that each row can be found and changed.", GuideTopic.Changes, KeyFields, AddKey)
        {
            Words = "primary key identity autoincrement sequence id",
            Changes = true,
            Flavors = SqlFlavor.All & ~SqlFlavor.Sqlite,
        },
    ];

    /// <summary>Describes the choices for duplicates.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] DuplicateFields(GuideForm form) =>
    [
        form.ChangedField(ColumnUse.Key),

        // Every column except the key is selected at first, so that the task proposes to delete only rows without any other difference.
        GuideForm.Checked(form.ColumnsField(Same, "Rows are duplicates when these are equal", ColumnUse.Group, 0), static (table, name) => !SqlList.Contains(table.RowKey, name)),
        form.ColumnField(TaskFields.Order, "Keep the row by", ColumnUse.Key),
        FormField.Choice(Keep, "with the", new("smallest or earliest value", "ASC"), new("largest or latest value", "DESC")),
    ];

    /// <summary>Writes the removal of duplicates.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    /// <exception cref="ArgumentException">A row of the table cannot be told apart from the others.</exception>
    private static GuideScript RemoveDuplicates(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var from = form.From(values);
        var same = SqlList.Join(GuideForm.Selected(values, Same), form.Read);
        var identity = Identity(form, table);

        var number = $"row_number() OVER (PARTITION BY {same} ORDER BY {string.Join(SqlList.Comma, Order(form, table, values, identity))})";
        var delete = form.Source.Flavor is SqlFlavor.SqlServer
            ? $"WITH q AS (SELECT {number} AS place FROM {from})\nDELETE FROM q WHERE place > 1"
            : RemoveCopies(from, identity, number);
        var place = GuideForm.Free(table, "copy_number");
        var copies = $"FROM (\n    SELECT t.*, {number} AS {place}\n    FROM {from} AS t) AS q\nWHERE {place} > 1";
        return new($"Rows of {table.Item.Name} that will be deleted, because an equal row stays. Rows without values in these columns are equal too.", $"SELECT *\n{copies}")
        {
            Order = $"ORDER BY {same}, {place}",
            CanBeView = false,
            Reads = [table],
            Change = new(table, Delete, [delete]) { Count = $"SELECT count(*) AS n {copies}", Outcome = Deleted, IsDanger = true },
        };
    }

    /// <summary>Lists what decides which of some equal rows stays.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="values">Values.</param>
    /// <param name="identity">Values that tell the rows apart.</param>
    /// <returns>The chosen column and the key, which decides between equal values, so that the preview and the change select the same rows.</returns>
    private static List<string> Order(GuideForm form, TableModel table, FormValues values, string[] identity)
    {
        var chosen = form.Value(values, TaskFields.Order);
        var keys = new List<string> { $"{chosen} {values.Text(Keep)}" };
        foreach (var key in table.RowKey.Count == 0 ? identity : SqlList.Map(table.RowKey, form.Read))
        {
            if (key != chosen)
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>Writes what tells the rows of a table apart.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <returns>The key columns, the internal number of a row, or one value with all key columns for ReactiveDB, which compares only single values.</returns>
    /// <exception cref="ArgumentException">Equal rows of the table cannot be told apart.</exception>
    private static string[] Identity(GuideForm form, TableModel table) => form.Source.Flavor switch
    {
        SqlFlavor.SqlServer => [],
        SqlFlavor.Native when table.RowKey.Count > 1 => [$"struct_pack({SqlList.Join(table.RowKey, name => $"{SqlName.Simple(name, Column)} := {form.Read(name)}")})"],
        _ when table.RowKey.Count != 0 => SqlList.Map(table.RowKey, form.Read),
        SqlFlavor.PostgreSql => ["ctid"],
        SqlFlavor.Sqlite => ["rowid"],
        _ => throw new ArgumentException($"{table.Item.Name} needs a key column first. The task \"Number the rows of a table\" adds one."),
    };

    /// <summary>Writes the removal of the rows that are not the first of their group.</summary>
    /// <param name="from">SQL name of the table.</param>
    /// <param name="identity">Values that tell the rows apart.</param>
    /// <param name="number">SQL expression with the position in the group.</param>
    /// <returns>The statement. The inner query is complete before the change starts, which MySQL and MariaDB require.</returns>
    private static string RemoveCopies(string from, string[] identity, string number)
    {
        var (inner, outer) = (new string[identity.Length], new string[identity.Length]);
        for (var index = 0; index < identity.Length; index++)
        {
            outer[index] = $"k{SqlParts.Whole(index + 1)}";
            inner[index] = $"{identity[index]} AS {outer[index]}";
        }

        var rows = identity.Length == 1 ? identity[0] : $"({string.Join(SqlList.Comma, identity)})";
        var numbered = $"SELECT {string.Join(SqlList.Comma, inner)}, {number} AS place FROM {from}";
        return $"DELETE FROM {from}\nWHERE {rows} IN (SELECT {string.Join(SqlList.Comma, outer)} FROM ({numbered}) AS q WHERE place > 1)";
    }

    /// <summary>Describes the choices for old rows.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] OldFields(GuideForm form) =>
    [
        form.ChangedField(ColumnUse.Date),
        form.ColumnField(TaskFields.Order, "Age by", ColumnUse.Date),
        TaskFields.WholeField(Age, "Older than", FirstAge),
        FormField.Choice(Unit, "Unit", new("years", Years), new("months", Months), new("days", "days")),
        FormField.Check(IsKept, "Copy the rows into another table first"),
        FormField.Text(Archive, "Name of the other table") with
        {
            IsVisible = static values => values.Flag(IsKept),
            Suggest = static values => values.Choice<TableModel>(GuideForm.Table) is { } table ? $"{table.Item.Name}_archive" : string.Empty,
            Help = "The table is created when it does not exist.",
        },
    ];

    /// <summary>Writes the removal of old rows.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    private static GuideScript RemoveOld(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var from = form.From(values);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = TaskFields.Whole(values, Age);
        var limit = Earlier(today, age, values.Text(Unit));
        var day = limit.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var condition = RowCondition.Write(form, table, form.Definition(values, TaskFields.Order), new(FilterOperator.Less, [day]));
        var delete = $"DELETE FROM {from}\nWHERE {condition}";
        var change = new GuideChange(table, Delete, [delete]) { Count = $"SELECT count(*) AS n FROM {from} WHERE {condition}", Outcome = Deleted, IsDanger = true };
        if (values.Flag(IsKept))
        {
            change = Move(form, values, table, change, condition);
        }

        var target = values.Flag(IsKept) ? $" They are copied into {values.Text(Archive)} first." : string.Empty;
        return new($"Rows of {table.Item.Name} with {form.Name(values, TaskFields.Order)} before {day}.{target}", $"SELECT *\nFROM {from}\nWHERE {condition}")
        {
            Order = $"ORDER BY {form.Value(values, TaskFields.Order)}",
            CanBeView = false,
            Reads = [table],
            Change = change,
        };
    }

    /// <summary>Calculates the first day that is not old.</summary>
    /// <param name="today">Current day.</param>
    /// <param name="age">Number of units.</param>
    /// <param name="unit">Unit.</param>
    /// <returns>The day.</returns>
    /// <exception cref="ArgumentException">The calendar does not go back so far.</exception>
    private static DateOnly Earlier(DateOnly today, int age, string unit)
    {
        try
        {
            return unit switch
            {
                Years => today.AddYears(-age),
                Months => today.AddMonths(-age),
                _ => today.AddDays(-age),
            };
        }
        catch (ArgumentOutOfRangeException error)
        {
            throw new ArgumentException("The calendar does not go back so far. Enter a smaller number.", error);
        }
    }

    /// <summary>Copies the rows into another table before they are deleted.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="table">Table.</param>
    /// <param name="change">Removal of the rows.</param>
    /// <param name="condition">SQL condition for the rows.</param>
    /// <returns>The change of both tables.</returns>
    /// <exception cref="ArgumentException">The other table has no name or not the same columns.</exception>
    private static GuideChange Move(GuideForm form, FormValues values, TableModel table, GuideChange change, string condition)
    {
        var name = values.Text(Archive);
        if (name.Length == 0 || name.Equals(table.Item.Name, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Enter the name of another table.");
        }

        var existing = Existing(form, table.Item, name);
        var columns = new List<string>();
        foreach (var column in table.Columns)
        {
            if (column.Computed is null)
            {
                columns.Add(column.Name);
            }

            if (existing is not null && existing.Column(column.Name) is null)
            {
                throw new ArgumentException($"{name} exists already and has no column {column.Name}. Enter another name.");
            }
        }

        var archive = existing ?? Copy(table, name);
        var names = SqlList.Join(columns, form.Read);
        var insert = $"INSERT INTO {form.Source.Dialect.Relation(archive.Item)} ({names})\nSELECT {names}\nFROM {form.From(values)}\nWHERE {condition}";
        return change with
        {
            Verb = "Archive",
            Outcome = $"moved to {name}",
            Statements = [insert, .. change.Statements],
            Before = existing is null ? form.Source.Dialect.Script(form.Source.Dialect.Create(archive)).TrimEnd(';', '\n', '\r', ' ') : string.Empty,
            Receiver = archive,
            Text = $"The rows are copied into {name} and then deleted from {table.Item.Name}.",
        };
    }

    /// <summary>Finds a table of the same schema.</summary>
    /// <param name="form">Form.</param>
    /// <param name="item">Table of the schema.</param>
    /// <param name="name">Wanted name.</param>
    /// <returns>The table, or null.</returns>
    private static TableModel? Existing(GuideForm form, CatalogItem item, string name)
    {
        foreach (var table in form.Tables)
        {
            if (table.Item.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && table.Item.Schema == item.Schema && table.Item.Database == item.Database)
            {
                return table;
            }
        }

        return null;
    }

    /// <summary>Describes a table with the same columns and key, but without relations and automatic values.</summary>
    /// <param name="table">Table.</param>
    /// <param name="name">Name of the copy.</param>
    /// <returns>The definition.</returns>
    private static TableModel Copy(TableModel table, string name)
    {
        var columns = SqlList.Map(table.Columns, static column => column with { IsIdentity = false, Default = null, Computed = null, Original = null });
        var keys = new List<KeyModel>();
        foreach (var key in table.Keys)
        {
            if (key.IsPrimary)
            {
                keys.Add(key with { Name = null });
            }
        }

        return new(table.Item with { Name = name }, columns, keys, [], [], []);
    }

    /// <summary>Describes the choices of a new key.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] KeyFields(GuideForm form)
    {
        var table = form.ChangedField(ColumnUse.Any);
        var choices = new List<FormChoice>();
        foreach (var choice in table.Choices)
        {
            if (choice.Result is TableModel { RowKey.Count: 0 })
            {
                choices.Add(choice);
            }
        }

        var help = choices.Count == 0 ? $"Every table of {form.Source.Session.Name} has a key already." : string.Empty;
        table = table with { Choices = choices, Help = help, Default = choices.Count == 0 ? null : choices[0].Result };
        return [table, FormField.Text(Column, "Name of the new column", "id") with { IsRequired = true }];
    }

    /// <summary>Writes a new key.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The preview and the change.</returns>
    /// <exception cref="ArgumentException">The name is missing or in use.</exception>
    private static GuideScript AddKey(GuideForm form, FormValues values)
    {
        if (values.Choice<TableModel>(GuideForm.Table) is not { } table)
        {
            throw new ArgumentException("Every table has a key already.");
        }

        var name = values.Text(Column);
        if (name.Length == 0 || GuideForm.Free(table, name) != name)
        {
            throw new ArgumentException(name.Length == 0 ? "Enter a name for the new column." : $"{table.Item.Name} has a column named {name} already.");
        }

        var from = form.From(values);
        var column = form.Source.Dialect.Declared(name);
        IReadOnlyList<string> statements = form.Source.Flavor switch
        {
            SqlFlavor.PostgreSql => [$"ALTER TABLE {from} ADD COLUMN {column} BIGINT GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY"],
            SqlFlavor.MySql => [$"ALTER TABLE {from} ADD COLUMN {column} BIGINT NOT NULL AUTO_INCREMENT PRIMARY KEY FIRST"],
            SqlFlavor.SqlServer => [$"ALTER TABLE {from} ADD {column} bigint IDENTITY(1, 1) NOT NULL PRIMARY KEY"],
            _ => Number(form, table, from, column),
        };
        var order = form.Source.Flavor is SqlFlavor.SqlServer ? "ORDER BY (SELECT NULL)" : string.Empty;
        var sql = $"SELECT row_number() OVER ({order}) AS {column}, t.*\nFROM {from} AS t";
        return new($"The rows of {table.Item.Name} with a number in the new column {name}. The database decides about the order of the numbers.", sql)
        {
            CanBeView = false,
            Reads = [table],
            Change = new(table, $"Number the rows of {table.Item.Name}", statements)
            {
                Outcome = $"{table.Item.Name} has the key {name} now",
                Text = $"{table.Item.Name} gets the new column {name}. New rows are numbered automatically.",
            },
        };
    }

    /// <summary>Writes a new key for ReactiveDB, which numbers rows with a sequence.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table.</param>
    /// <param name="from">SQL name of the table.</param>
    /// <param name="column">SQL name of the column.</param>
    /// <returns>The statements.</returns>
    private static string[] Number(GuideForm form, TableModel table, string from, string column)
    {
        // Sequences and constraints have simple names and belong to no schema.
        var name = string.Create(table.Item.Name.Length, table.Item.Name, static (letters, text) =>
        {
            for (var index = 0; index < letters.Length; index++)
            {
                letters[index] = char.IsAsciiLetterOrDigit(text[index]) ? text[index] : '_';
            }
        });
        var sequence = $"{name}_{column}_seq";
        return
        [
            $"CREATE SEQUENCE {sequence} START 1",
            $"ALTER TABLE {from} ADD COLUMN {column} BIGINT DEFAULT nextval({form.Literal(sequence)})",
            $"ALTER TABLE {from} ADD CONSTRAINT pk_{name} PRIMARY KEY ({column})",
        ];
    }
}
