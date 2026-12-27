// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Settings of a ReactiveDB database with plain descriptions.</summary>
internal static class NativeSettings
{
    /// <summary>Folder that queries may read files from. The application keeps it, not the engine.</summary>
    private const string WorkingFolder = "working folder";

    /// <summary>Name of the schema that receives new tables.</summary>
    private const string SchemaSetting = "schema";

    /// <summary>Names of the schemas that are searched.</summary>
    private const string PathSetting = "search_path";

    /// <summary>Field of the new value.</summary>
    private const string ValueField = "value";

    /// <summary>Label for an editable setting.</summary>
    private const string NewValueLabel = "New value";

    /// <summary>Largest number of digits that the engine accepts.</summary>
    private const int LargestDigits = 100_000;

    /// <summary>Largest number of workers that the engine accepts.</summary>
    private const int LargestWorkers = 16;

    /// <summary>Largest number of log entries that the engine accepts.</summary>
    private const int LargestLog = 65_536;

    /// <summary>Settings with a whole number: name, largest value and description.</summary>
    private static readonly (string Name, decimal Maximum, string Text)[] Numbers =
    [
        ("aggregate_workers", LargestWorkers, "Most workers that calculate the totals of a whole table together. One worker is the default."),
        ("bignum_max_digits", LargestDigits, "Most digits of a BIGNUM value. A lower limit protects against very slow calculations."),
        ("buffer_max_rows", int.MaxValue, "Most rows that one step of a query, such as sorting, may keep in memory before it stops with an error."),
        ("logging_capacity", LargestLog, "Most log entries that stay in memory. The oldest entries make room for new ones."),
        ("query_memory_bytes", long.MaxValue, "Most bytes that sorting in one query may keep in memory. A lower limit moves the rest to temporary files."),
        ("query_spill_bytes", long.MaxValue, "Most bytes of temporary files that one query may use before it stops with an error."),
        ("recursive_max_bytes", long.MaxValue, "Most bytes that a recursive query (WITH RECURSIVE) may collect before it stops with an error."),
        ("recursive_max_iterations", int.MaxValue, "Most rounds of a recursive query before it stops with an error."),
        ("recursive_max_rows", int.MaxValue, "Most rows that a recursive query may collect before it stops with an error."),
    ];

    /// <summary>Gets the actions on a setting.</summary>
    internal static IReadOnlyList<AdminAction> Actions { get; } =
    [
        new("Change…", "Give this setting another value", ChangeAsync) { IsDefault = true },
        new("Reset", "Return to the default value", ResetAsync) { Applies = static row => row.Text(AdminNames.Value) != row.Text(AdminNames.Default) },
    ];

    /// <summary>Reads the settings of the engine and of the application for this database.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>One row for each setting.</returns>
    internal static async Task<AdminTable> ReadAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var table = await NativeQueries.Settings.ReadAsync(session.Snapshot, cancellationToken).ConfigureAwait(false);
        var rows = new List<object?[]>(table.Rows.Length + 1);
        for (var index = 0; index < table.Rows.Length; index++)
        {
            var row = table.Row(index);
            rows.Add([.. table.Rows[index][..^1], Describe(row.Text(AdminNames.Name)) ?? row.Text(AdminNames.Description)]);
        }

        const string about = "Folder that queries may read files from, such as SELECT * FROM read_csv('sales.csv'). Files elsewhere are refused.";
        rows.Add([WorkingFolder, session.WorkingFolder, NativeStoreRoot(session), about]);
        return table with { Rows = [.. rows] };
    }

    /// <summary>Lists facts about the engine.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Names and values.</returns>
    internal static async Task<AdminTable> EngineAsync(NativeSession session, CancellationToken cancellationToken)
    {
        var facts = AdminFact.From(await NativeQueries.Version.ReadAsync(session.Snapshot, cancellationToken).ConfigureAwait(false));
        facts.Add(new("Framework", System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription));
        return new([new(AdminNames.Name), new(AdminNames.Value)], [.. facts.ConvertAll(static fact => new object?[] { fact.Name, fact.Value })]);
    }

    /// <summary>Creates the input for a setting.</summary>
    /// <param name="row">Setting.</param>
    /// <param name="name">Name.</param>
    /// <returns>The field.</returns>
    internal static FormField CreateField(AdminRow row, string name)
    {
        var value = row.Text(AdminNames.Value);
        if (name == WorkingFolder)
        {
            return FormField.Folder(ValueField, "Folder") with { Default = value, IsRequired = true };
        }

        var help = $"The default is {row.Text(AdminNames.Default)}.";
        if (Choices(name) is { } choices)
        {
            return FormField.Choice(ValueField, NewValueLabel, choices) with
            {
                Default = value.ToLowerInvariant(),
                IsRequired = true,
                Help = help,
            };
        }

        var position = Array.FindIndex(Numbers, number => number.Name == name);
        if (position < 0)
        {
            return FormField.Text(ValueField, NewValueLabel, value) with { IsRequired = true, Help = help };
        }

        var present = decimal.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 1;
        return FormField.Number(ValueField, NewValueLabel, present) with { IsWhole = true, IsRequired = true, Minimum = 1, Maximum = Numbers[position].Maximum, Help = help };
    }

    /// <summary>Writes a value for SET.</summary>
    /// <param name="name">Setting.</param>
    /// <param name="values">Form values.</param>
    /// <returns>A number or a quoted text.</returns>
    internal static string Literal(string name, FormValues values)
    {
        if (IsSwitch(name))
        {
            return values.Text(ValueField);
        }

        return Array.Exists(Numbers, number => number.Name == name)
            ? values.Whole(ValueField).ToString(CultureInfo.InvariantCulture)
            : SqlDialects.Native.Literal(values.Text(ValueField).Trim());
    }

    /// <summary>Tests for a setting that is on or off.</summary>
    /// <param name="name">Setting.</param>
    /// <returns>Whether the value is true or false.</returns>
    private static bool IsSwitch(string name) => name is "ieee_floating_point_ops" or "integer_division" or "enable_logging" or "logging_flush";

    /// <summary>Lists the values of a setting with a fixed set of values.</summary>
    /// <param name="name">Setting.</param>
    /// <returns>The choices, or null for another kind of setting.</returns>
    private static FormChoice[]? Choices(string name) => name switch
    {
        _ when IsSwitch(name) => [new("On", "true"), new("Off", "false")],
        "arithmetic_profile" => [new("Legacy", "legacy"), new("Version 1", "v1")],
        "logging_level" => [new("Everything", "debug"), new("Information and errors", "info"), new("Errors", "error")],
        "logging_storage" => [new("Memory", "memory"), new("Error output of the application", "stderr")],
        "logging_component" => [new("All", "all"), new("Queries", "query"), new("Transactions", "transaction"), new("Storage", "storage")],
        _ => null,
    };

    /// <summary>Selects the folder that a database starts with.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The folder of the file, or null for a database in memory.</returns>
    private static string? NativeStoreRoot(NativeSession session) => session.Store.Path is { } path ? Data.Native.NativeStore.Root(path) : null;

    /// <summary>Selects the description of a setting.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Plain text, or null for a setting of a newer engine.</returns>
    private static string? Describe(string name)
    {
        foreach (var number in Numbers)
        {
            if (number.Name == name)
            {
                return number.Text;
            }
        }

        return name switch
        {
            SchemaSetting => "Schema that receives a new table when its name has no schema.",
            PathSetting => "Schemas that are searched for a table without a schema, separated by commas. The first match wins.",
            "TimeZone" => "Time zone for times with a time zone, such as Europe/London. Stored values do not change.",
            "ieee_floating_point_ops" => "Use IEEE floating-point results for division by zero when enabled; otherwise division by zero raises an error.",
            "integer_division" => "Use integer division for / when both operands are integers.",
            "arithmetic_profile" => "The legacy profile keeps the existing arithmetic behavior. The v1 profile rejects zero divisors for // and for % on exact numbers.",
            "enable_logging" => "Keep a log of queries, transactions and storage. SELECT * FROM reactivedb_logs() shows it.",
            "logging_level" => "Least important entries that the log keeps.",
            "logging_storage" => "Place that receives the log entries.",
            "logging_component" => "Part of the engine that the log covers.",
            "logging_flush" => "Write each log entry at once. This is slower, but no entry is lost when the application stops.",
            "query_spill_directory" => "Folder for the temporary files of large queries. It needs a complete path.",
            _ => null,
        };
    }

    /// <summary>Asks for another value and applies it.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ChangeAsync(AdminTarget target)
    {
        var session = (NativeSession)target.Context.Session;
        var name = target.Row.Text(AdminNames.Name);
        var isFolder = name == WorkingFolder;
        var spec = new FormSpec($"Change {name}", "Change", [CreateField(target.Row, name)])
        {
            Text = target.Row.Text(AdminNames.Description),
            Session = isFolder ? null : session,
            Sql = isFolder ? null : values => $"SET {name} = {Literal(name, values)};",
            Submit = (values, _, token) => isFolder ? SetFolderAsync(session, values.Text(ValueField)) : session.ExecuteAsync($"SET {name} = {Literal(name, values)}", token).AsTask(),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is null)
        {
            return;
        }

        target.Shell.Work.Report($"{name} was changed.");
        target.Refresh();
    }

    /// <summary>Returns to the default value.</summary>
    /// <param name="target">Row.</param>
    /// <returns>Completion of the change.</returns>
    private static async Task ResetAsync(AdminTarget target)
    {
        var session = (NativeSession)target.Context.Session;
        var name = target.Row.Text(AdminNames.Name);
        if (name == WorkingFolder)
        {
            session.WorkingFolder = NativeStoreRoot(session);
        }
        else
        {
            _ = await Task.Run(() => session.ExecuteAsync($"RESET {name}", CancellationToken.None).AsTask());
        }

        target.Shell.Work.Report($"{name} has its default value again.");
        target.Refresh();
    }

    /// <summary>Changes the folder for file queries.</summary>
    /// <param name="session">Source.</param>
    /// <param name="folder">Folder.</param>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="State.InputException">The folder does not exist.</exception>
    private static Task SetFolderAsync(NativeSession session, string folder)
    {
        if (!Directory.Exists(folder))
        {
            throw new State.InputException($"The folder '{folder}' does not exist.");
        }

        session.WorkingFolder = folder;
        return Task.CompletedTask;
    }
}
