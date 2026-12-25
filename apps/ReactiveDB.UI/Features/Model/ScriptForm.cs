// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Model;

/// <summary>Asks what a script contains and writes it to an editor or file.</summary>
/// <param name="session">Source.</param>
/// <param name="item">Table, view, schema or attached database, or null for the whole source.</param>
internal sealed class ScriptForm(IDataSession session, CatalogItem? item)
{
    /// <summary>Most characters that an editor shows without delays.</summary>
    private const long EditorLimit = 4_000_000;

    /// <summary>First suggestion for the number of rows.</summary>
    private const int UsualRows = 1000;

    /// <summary>Field of the dialect.</summary>
    private const string TargetField = "target";

    /// <summary>Field of the DROP statements.</summary>
    private const string DropsField = "drops";

    /// <summary>Field of the rows.</summary>
    private const string RowsField = "rows";

    /// <summary>Field of the number of rows.</summary>
    private const string LimitField = "limit";

    /// <summary>Field that tells whether the result is a file.</summary>
    private const string ResultField = "result";

    /// <summary>Field of the file.</summary>
    private const string FileField = "file";

    /// <summary>Products for which a script can be written.</summary>
    private static readonly (string Name, ISqlDialect Dialect)[] Targets =
    [
        ("ReactiveDB", SqlDialects.Native),
        ("PostgreSQL", SqlDialects.PostgreSql),
        ("MySQL or MariaDB", SqlDialects.MySql),
        ("SQLite", SqlDialects.Sqlite),
        ("SQL Server", SqlDialects.SqlServer),
    ];

    /// <summary>Name of what is written.</summary>
    private readonly string _name = item?.Name ?? session.Name;

    /// <summary>Script in memory for an editor, or null for a file.</summary>
    private string? _text;

    /// <summary>Finished script.</summary>
    private ScriptWriter? _script;

    /// <summary>Writes a script.</summary>
    /// <param name="target">Source and entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var form = new ScriptForm(target.Source, target.Item is { Kind: CatalogKind.Source } ? null : target.Item);
        if (await FormDialog.ShowAsync(target.Shell, form.Create()) is { } values)
        {
            form.Show(target.Shell, values);
        }
    }

    /// <summary>Describes the dialog.</summary>
    /// <returns>The form.</returns>
    internal FormSpec Create() => new($"Script {_name}", "Write script", Fields()) { Text = "Writes the statements that create the definitions again, in an order that works.", Submit = WriteAsync };

    /// <summary>Reads the answers.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>Options of the script.</returns>
    private static ScriptOptions Options(FormValues values)
    {
        var target = values.Choice<ISqlDialect>(TargetField)!;
        var name = Array.Find(Targets, entry => entry.Dialect == target).Name;
        return new(target, name) { HasDrops = values.Flag(DropsField), HasRows = values.Flag(RowsField), RowLimit = (long?)values.Number(LimitField) };
    }

    /// <summary>Lists the questions.</summary>
    /// <returns>Fields.</returns>
    private FormField[] Fields()
    {
        var targets = new List<FormChoice>(Targets.Length);
        foreach (var (name, dialect) in Targets)
        {
            var isSource = dialect == session.Dialect;
            targets.Insert(isSource ? 0 : targets.Count, new(name, dialect, isSource ? "This source" : string.Empty));
        }

        return
        [
            FormField.Choice(TargetField, "Write for", [.. targets]) with
            {
                Help = "For another product the types, keys and simple conditions are converted. The script lists what could not be converted.",
            },
            FormField.Check(DropsField, "Remove existing tables first") with { Help = "Adds DROP statements. Running the script then deletes the rows of these tables." },
            FormField.Check(RowsField, "Add the rows"),
            FormField.Number(LimitField, "Most rows of each table", UsualRows) with
            {
                IsWhole = true,
                Minimum = 1,
                Help = "Leave this empty to write all rows.",
                IsVisible = static values => values.Flag(RowsField),
            },
            FormField.Choice(ResultField, "Result", new("Open in a new editor", false), new("Save as a file", true)),
            FormField.SaveFile(FileField, "File", ("SQL script", [".sql"])) with
            {
                IsRequired = true,
                Validate = static values => ExportForm.CheckPath(values.Text(FileField)),
                IsVisible = static values => values.Choice<bool>(ResultField),
            },
        ];
    }

    /// <summary>Writes the script on a worker thread.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="progress">Receives the present table.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Completion of the script.</returns>
    /// <exception cref="InputException">There is nothing to write, or the script is too long for an editor.</exception>
    private async Task WriteAsync(FormValues values, IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        progress.Report(new("Reading the definitions"));
        var contents = await ModelContents.ReadAsync(session.Catalog!, item, null, cancellationToken).ConfigureAwait(false);
        if (contents is { Tables.Count: 0, Sequences.Count: 0, Routines.Count: 0 })
        {
            throw new InputException($"{_name} has nothing to write yet.");
        }

        var options = Options(values);
        if (values.Choice<bool>(ResultField))
        {
            await TextFile.WriteAsync(values.Text(FileField), WriteFileAsync, cancellationToken).ConfigureAwait(false);
            return;
        }

        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        _script = new(session, contents, options, text) { LengthLimit = EditorLimit };
        await _script.WriteAsync(progress, cancellationToken).ConfigureAwait(false);
        _text = text.ToString();

        Task WriteFileAsync(TextWriter writer)
        {
            _text = null;
            _script = new(session, contents, options, writer);
            return _script.WriteAsync(progress, cancellationToken);
        }
    }

    /// <summary>Shows the finished script and describes it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="values">Answers.</param>
    private void Show(AppShell shell, FormValues values)
    {
        var (tables, rows, notes) = (Tables(_script!.Tables), _script.Rows, _script.Notes.Count);
        var written = rows == 0 ? tables : $"{tables} and {StatusText.Count(rows, "row")}";
        if (_text is not null)
        {
            shell.OpenEditor!(session, _text, $"Script of {_name}");
        }
        else
        {
            written = $"{written} to {values.Text(FileField)}";
        }

        var limited = _script.LimitedTables == 0 ? string.Empty : $" {Tables(_script.LimitedTables)} {(_script.LimitedTables == 1 ? "has" : "have")} more rows than the script.";
        shell.Work.Report(notes == 0 ? $"Wrote {written}.{limited}" : $"Wrote {written}.{limited} The beginning of the script lists {StatusText.Count(notes, "difference")} from the source.");

        static string Tables(int count) => StatusText.Count(count, "table");
    }
}
