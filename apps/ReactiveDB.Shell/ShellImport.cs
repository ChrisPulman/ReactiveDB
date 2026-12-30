// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.Shell;

/// <summary>Imports explicitly selected formats through the SQL constraint path.</summary>
public static class ShellImport
{
    /// <summary>Imports records atomically and reports counts on the diagnostic channel.</summary>
    /// <param name="connection">Destination connection with no active transaction.</param>
    /// <param name="args">Options followed by file and literal table name.</param>
    /// <param name="diagnostics">Counts and bounded rejection diagnostics.</param>
    /// <param name="ct">Cancellation before commit rolls back the import.</param>
    /// <returns>Import completion.</returns>
    public static async Task ExecuteAsync(DatabaseConnection connection, IReadOnlyList<string> args, TextWriter diagnostics, CancellationToken ct)
    {
        var options = Options.Parse(args);
        using var input = new StreamReader(options.File);
        var state = new ImportState(connection, diagnostics, options);
        _ = await connection.ExecuteSqlAsync("BEGIN", ct).ConfigureAwait(false);
        System.Runtime.ExceptionServices.ExceptionDispatchInfo? failure = null;
        try
        {
            await state.LoadAsync(input, ct).ConfigureAwait(false);
            _ = await connection.ExecuteSqlAsync("COMMIT", ct).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _ = await connection.ExecuteSqlAsync("ROLLBACK", CancellationToken.None).ConfigureAwait(false);
            await diagnostics.WriteLineAsync($"Imported 0 rows; import rolled back after reading {state.Records} records.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            failure = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error);
        }

        failure?.Throw();
        var message = $"Imported {state.Inserted} rows; rejected {state.Rejected} rows.";
        await diagnostics.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
    }

    /// <summary>Limits savepoint recovery to expected row errors when explicitly enabled.</summary>
    /// <param name="limit">Requested rejection allowance.</param>
    /// <param name="error">Row failure.</param>
    /// <returns>Whether to recover the row.</returns>
    internal static bool CanReject(int limit, Exception error) => limit > 0 && error is FormatException or InvalidOperationException or ArgumentException or OverflowException;

    /// <summary>Owns counters and header state for one import.</summary>
    /// <param name="connection">Destination connection.</param>
    /// <param name="diagnostics">Diagnostic channel.</param>
    /// <param name="options">Validated options.</param>
    private sealed class ImportState(DatabaseConnection connection, TextWriter diagnostics, Options options)
    {
        /// <summary>Names supplied by the CSV header.</summary>
        private string[]? _columns;

        /// <summary>Gets the current source record number, including skipped and header records.</summary>
        internal long Records { get; private set; }

        /// <summary>Gets the successful row count.</summary>
        internal long Inserted { get; private set; }

        /// <summary>Gets the rejected row count.</summary>
        internal long Rejected { get; private set; }

        /// <summary>Stages schema and records inside the caller-owned transaction.</summary>
        /// <param name="input">Input file.</param>
        /// <param name="ct">Cancellation.</param>
        /// <returns>Staging completion.</returns>
        internal async Task LoadAsync(StreamReader input, CancellationToken ct)
        {
            if (options.Schema is { } schema)
            {
                _ = await connection.ExecuteSqlAsync($"CREATE TABLE {Identifier(options.Table)} ({schema})", ct).ConfigureAwait(false);
            }

            await ReadRecordsAsync(input, ct).ConfigureAwait(false);
        }

        /// <summary>Validates a literal identifier for the engine's word-based write grammar.</summary>
        /// <param name="name">Identifier text.</param>
        /// <returns>Validated SQL identifier.</returns>
        /// <exception cref="FormatException">The identifier cannot be represented by the write grammar.</exception>
        private static string Identifier(string name)
        {
            if (name.Length == 0)
            {
                throw new FormatException("An import identifier cannot be empty.");
            }

            foreach (var character in name)
            {
                if (!char.IsLetterOrDigit(character) && char.GetUnicodeCategory(character) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.ConnectorPunctuation))
                {
                    throw new FormatException("Import identifiers must contain only SQL word characters.");
                }
            }

            return name;
        }

        /// <summary>Quotes a nullable string value.</summary>
        /// <param name="value">Value text.</param>
        /// <returns>SQL literal.</returns>
        private static string Literal(string? value) => value is null ? "NULL" : $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

        /// <summary>Detaches a record before yielding it to the importer.</summary>
        /// <param name="line">One JSON object.</param>
        /// <returns>Decoded fields.</returns>
        private static Field[] ParseLine(string line)
        {
            using var document = JsonDocument.Parse(line);
            return JsonRow(document.RootElement);
        }

        /// <summary>Preserves numeric lexemes and object names without dynamic serialization.</summary>
        /// <param name="element">One record.</param>
        /// <returns>Detached fields.</returns>
        /// <exception cref="FormatException">The record is not an object.</exception>
        private static Field[] JsonRow(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                throw new FormatException("An import JSON record must be an object.");
            }

            var fields = new List<Field>();
            foreach (var property in element.EnumerateObject())
            {
                var value = property.Value;
                var literal = value.ValueKind switch
                {
                    JsonValueKind.Null => "NULL",
                    JsonValueKind.True => "TRUE",
                    JsonValueKind.False => "FALSE",
                    JsonValueKind.Number => value.GetRawText(),
                    JsonValueKind.String => Literal(value.GetString()),
                    _ => Literal(value.GetRawText()),
                };
                fields.Add(new(property.Name, null, literal));
            }

            return [.. fields];
        }

        /// <summary>Validates names from a header or JSON object.</summary>
        /// <param name="row">Record fields.</param>
        /// <param name="header">Whether field values contain header names.</param>
        /// <returns>Validated names.</returns>
        /// <exception cref="FormatException">A header contains a null name.</exception>
        private static string[] Names(Field[] row, bool header)
        {
            var names = new string[row.Length];
            for (var index = 0; index < row.Length; index++)
            {
                var name = header ? row[index].Value : row[index].Name;
                names[index] = Identifier(name ?? throw new FormatException("A header name cannot be null."));
            }

            return names;
        }

        /// <summary>Skips the requested prefix and consumes a header before staging data.</summary>
        /// <param name="row">Detached fields.</param>
        /// <param name="ct">Statement cancellation.</param>
        /// <returns>Staging completion.</returns>
        private Task ConsumeAsync(Field[] row, CancellationToken ct)
        {
            Records++;
            if (Records <= options.Skip)
            {
                return Task.CompletedTask;
            }

            if (options.Format == "csv" && options.Header && _columns is null)
            {
                _columns = Names(row, true);
                return Task.CompletedTask;
            }

            return InsertAsync(row, ct);
        }

        /// <summary>Reads complete input records.</summary>
        /// <param name="reader">Input stream.</param>
        /// <param name="ct">Read cancellation.</param>
        /// <returns>Import completion.</returns>
        /// <exception cref="FormatException">JSON array framing is invalid.</exception>
        private async Task ReadRecordsAsync(StreamReader reader, CancellationToken ct)
        {
            if (options.Format == "csv")
            {
                var cursor = Csv.ReadAsync(reader, new(options.Delimiter, '"', options.NullValue), ct).GetAsyncEnumerator(ct);
                try
                {
                    while (await cursor.MoveNextAsync().ConfigureAwait(false))
                    {
                        var row = cursor.Current;
                        var fields = new Field[row.Length];
                        for (var index = 0; index < row.Length; index++)
                        {
                            fields[index] = new(string.Empty, row[index], Literal(row[index]));
                        }

                        await ConsumeAsync(fields, ct).ConfigureAwait(false);
                    }
                }
                finally
                {
                    await cursor.DisposeAsync().ConfigureAwait(false);
                }

                return;
            }

            if (options.Format == "json")
            {
                var text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
                using var document = JsonDocument.Parse(text);
                if (document.RootElement.ValueKind != JsonValueKind.Array)
                {
                    throw new FormatException("--json requires an array of objects; use --jsonlines for one object per line.");
                }

                foreach (var element in document.RootElement.EnumerateArray())
                {
                    ct.ThrowIfCancellationRequested();
                    await ConsumeAsync(JsonRow(element), ct).ConfigureAwait(false);
                }
            }
            else
            {
                while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
                {
                    await ConsumeAsync(ParseLine(line), ct).ConfigureAwait(false);
                }
            }
        }

        /// <summary>Stages one complete row with optional rejection recovery.</summary>
        /// <param name="row">Detached row.</param>
        /// <param name="ct">Cancellation.</param>
        /// <returns>Row completion.</returns>
        /// <exception cref="FormatException">Field count or rejection bound is invalid.</exception>
        private async Task InsertAsync(Field[] row, CancellationToken ct)
        {
            var names = options.Format == "csv" ? _columns : Names(row, false);
            if (names is not null && names.Length != row.Length)
            {
                throw new FormatException($"Import record {Records}: field count differs from header.");
            }

            var target = Identifier(options.Table);
            if (names is not null)
            {
                target = $"{target} ({string.Join(",", names)})";
            }

            var literals = new string[row.Length];
            for (var index = 0; index < row.Length; index++)
            {
                literals[index] = row[index].Literal;
            }

            if (options.RejectLimit > 0)
            {
                _ = await connection.ExecuteSqlAsync("SAVEPOINT shell_import_row", ct).ConfigureAwait(false);
            }

            await StageAsync($"INSERT INTO {target} VALUES ({string.Join(",", literals)})", names, ct).ConfigureAwait(false);
            if (options.RejectLimit > 0)
            {
                _ = await connection.ExecuteSqlAsync("RELEASE shell_import_row", ct).ConfigureAwait(false);
            }
        }

        /// <summary>Executes an insert and restores its savepoint on an explicitly tolerated row error.</summary>
        /// <param name="sql">Encoded insert statement.</param>
        /// <param name="names">Target columns, or ordinal input.</param>
        /// <param name="ct">Cancellation.</param>
        /// <returns>Staging completion.</returns>
        /// <exception cref="FormatException">The rejection limit is exceeded.</exception>
        private async Task StageAsync(string sql, string[]? names, CancellationToken ct)
        {
            try
            {
                Inserted += await connection.ExecuteSqlAsync(sql, ct).ConfigureAwait(false);
            }
            catch (Exception error) when (CanReject(options.RejectLimit, error))
            {
                _ = await connection.ExecuteSqlAsync("ROLLBACK TO shell_import_row", ct).ConfigureAwait(false);
                Rejected++;
                var columns = names is null ? "by ordinal" : string.Join(",", names);
                var message = $"Import record {Records}, columns {columns}: {error.Message}";
                await diagnostics.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
                if (Rejected > options.RejectLimit)
                {
                    throw new FormatException("Import rejection limit exceeded.", error);
                }
            }
        }
    }

    /// <summary>Validated import options; creation requires an explicit schema.</summary>
    private sealed class Options
    {
        /// <summary>Required positional argument count.</summary>
        private const int PositionalCount = 2;

        /// <summary>Gets or sets the format.</summary>
        internal string Format { get; set; } = string.Empty;

        /// <summary>Gets or sets the source path.</summary>
        internal string File { get; set; } = string.Empty;

        /// <summary>Gets or sets the literal target table.</summary>
        internal string Table { get; set; } = string.Empty;

        /// <summary>Gets or sets the explicit creation schema.</summary>
        internal string? Schema { get; set; }

        /// <summary>Gets or sets whether CSV starts with names.</summary>
        internal bool Header { get; set; } = true;

        /// <summary>Gets or sets the complete-record skip count.</summary>
        internal int Skip { get; set; }

        /// <summary>Gets or sets the explicit rejection bound.</summary>
        internal int RejectLimit { get; set; }

        /// <summary>Gets or sets the delimiter.</summary>
        internal char Delimiter { get; set; } = ',';

        /// <summary>Gets or sets the unquoted null marker.</summary>
        internal string NullValue { get; set; } = string.Empty;

        /// <summary>Gets or sets whether to create the target.</summary>
        private bool Create { get; set; }

        /// <summary>Parses options before any file or transaction opens.</summary>
        /// <param name="args">Command arguments.</param>
        /// <returns>Validated options.</returns>
        /// <exception cref="FormatException">Options conflict or are incomplete.</exception>
        internal static Options Parse(IReadOnlyList<string> args)
        {
            var result = new Options();
            var positional = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var index = 0; index < args.Count; index++)
            {
                var argument = args[index];
                if (!argument.StartsWith("--", StringComparison.Ordinal))
                {
                    positional.Add(argument);
                    continue;
                }

                if (!seen.Add(Key(argument)))
                {
                    throw new FormatException($"Duplicate or conflicting import option '{argument}'.");
                }

                if (!result.ApplyFlag(argument))
                {
                    result.ApplyValue(argument, Next(args, ref index));
                }
            }

            result.Validate(positional, seen);
            return result;
        }

        /// <summary>Groups mutually exclusive option names.</summary>
        /// <param name="argument">Option name.</param>
        /// <returns>Uniqueness key.</returns>
        private static string Key(string argument) => argument switch
        {
            "--csv" or "--json" or "--jsonlines" => "format",
            "--header" or "--no-header" => "header",
            "--create" or "--append" => "behavior",
            _ => argument,
        };

        /// <summary>Reads a mandatory option value.</summary>
        /// <param name="args">Arguments.</param>
        /// <param name="index">Current option index.</param>
        /// <returns>Following value.</returns>
        /// <exception cref="FormatException">A value is missing.</exception>
        private static string Next(IReadOnlyList<string> args, ref int index)
        {
            index++;
            return index < args.Count ? args[index] : throw new FormatException("Missing import option value.");
        }

        /// <summary>Parses a bounded nonnegative record count.</summary>
        /// <param name="text">Count text.</param>
        /// <returns>Record count.</returns>
        /// <exception cref="FormatException">The count is invalid.</exception>
        private static int Count(string text) => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException("Import count must be a nonnegative integer.");

        /// <summary>Applies a valueless option.</summary>
        /// <param name="argument">Option name.</param>
        /// <returns>Whether the option was recognized.</returns>
        private bool ApplyFlag(string argument)
        {
            switch (argument)
            {
                case "--csv" or "--json" or "--jsonlines":
                {
                    Format = argument[PositionalCount..];
                    break;
                }

                case "--header" or "--no-header":
                {
                    Header = argument == "--header";
                    break;
                }

                case "--create" or "--append":
                {
                    Create = argument == "--create";
                    break;
                }

                default:
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Applies a named option value.</summary>
        /// <param name="argument">Option name.</param>
        /// <param name="value">Option value.</param>
        /// <exception cref="FormatException">An option or value is invalid.</exception>
        private void ApplyValue(string argument, string value)
        {
            switch (argument)
            {
                case "--schema":
                {
                    Schema = value;
                    break;
                }

                case "--skip":
                {
                    Skip = Count(value);
                    break;
                }

                case "--reject-limit":
                {
                    RejectLimit = Count(value);
                    break;
                }

                case "--delimiter":
                {
                    Delimiter = value.Length == 1 ? value[0] : throw new FormatException("Delimiter must be one character.");
                    break;
                }

                case "--nullvalue":
                {
                    NullValue = value;
                    break;
                }

                default:
                {
                    throw new FormatException($"Unknown import option '{argument}'.");
                }
            }
        }

        /// <summary>Checks cross-option constraints.</summary>
        /// <param name="positional">File and table arguments.</param>
        /// <param name="seen">Option uniqueness keys.</param>
        /// <exception cref="FormatException">Required options or format constraints fail.</exception>
        private void Validate(List<string> positional, HashSet<string> seen)
        {
            if (Format.Length == 0 || positional.Count != PositionalCount || Create != (Schema is not null))
            {
                throw new FormatException("Usage: .import --csv|--json|--jsonlines [--create --schema DECLARATIONS|--append] [options] FILE TABLE");
            }

            if (Format != "csv" && (seen.Contains("header") || seen.Contains("--delimiter") || seen.Contains("--nullvalue")))
            {
                throw new FormatException("Header, delimiter and null marker options require --csv.");
            }

            _ = new CsvOptions(Delimiter, '"', NullValue);
            File = positional[0];
            Table = positional[1];
        }
    }

    /// <summary>A detached field and its encoded SQL value.</summary>
    /// <param name="Name">Object member name.</param>
    /// <param name="Value">CSV field value.</param>
    /// <param name="Literal">Encoded SQL literal.</param>
    private sealed record Field(string Name, string? Value, string Literal);
}
