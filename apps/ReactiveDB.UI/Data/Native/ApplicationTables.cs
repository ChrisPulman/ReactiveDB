// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>Opens database files that contain tables created by a .NET application.</summary>
/// <param name="path">Database path.</param>
/// <param name="askKey">Asks which field identifies a row, or null to use the suggested field.</param>
internal sealed class ApplicationTables(string path, Func<UnknownTable, CancellationToken, Task<string?>>? askKey)
{
    /// <summary>Text before the table name in the error raised for an unknown table.</summary>
    private const string UnknownPrefix = "Register table '";

    /// <summary>Message raised when a key is not unique.</summary>
    private const string DuplicateKey = "Duplicate primary key during recovery.";

    /// <summary>Problem shown after a key was not unique.</summary>
    private const string NotUnique = "Several rows have the same value in the field chosen before. Choose another field.";

    /// <summary>Repeats an operation, registering each table that it asks for with whole rows as keys.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="read">Reads a database with a schema.</param>
    /// <param name="names">Receives the names of application tables.</param>
    /// <returns>The result of the first successful attempt.</returns>
    internal static async Task<T> RegisterAsync<T>(Func<DatabaseSchema, Task<T>> read, List<string> names)
    {
        var schema = new DatabaseSchema();
        while (true)
        {
            try
            {
                return await read(schema).ConfigureAwait(false);
            }
            catch (InvalidOperationException exception) when (UnknownName(exception) is { } name && !names.Contains(name))
            {
                names.Add(name);
                schema = schema.Register(ApplicationShape.Whole(name), ApplicationRowsJson.Default.JsonElementArray);
            }
        }
    }

    /// <summary>Opens a database, asking about application tables when it has any.</summary>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The open file, its schema and its application tables.</returns>
    internal async Task<(DatabaseFile File, DatabaseSchema Schema, IReadOnlyList<ApplicationTable> Tables)> OpenAsync(CancellationToken cancellationToken)
    {
        var names = new List<string>();
        var (file, schema) = await RegisterAsync(
            async schema => (await DatabaseFile.OpenAsync(path, schema, cancellationToken).ConfigureAwait(false), schema),
            names).ConfigureAwait(false);
        if (names.Count == 0)
        {
            return (file, schema, []);
        }

        var shapes = new List<ApplicationShape>(names.Count);
        try
        {
            foreach (var name in names)
            {
                shapes.Add(await ApplicationShape.ReadAsync(name, file.Current, cancellationToken).ConfigureAwait(false));
            }
        }
        finally
        {
            await file.DisposeAsync().ConfigureAwait(false);
        }

        return await ReopenAsync(shapes, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Extracts the table name from the error raised for an unknown table.</summary>
    /// <param name="exception">Opening error.</param>
    /// <returns>The name, or null for another error.</returns>
    private static string? UnknownName(InvalidOperationException exception)
    {
        var message = exception.Message;
        var end = message.LastIndexOf('\'');
        return message.StartsWith(UnknownPrefix, StringComparison.Ordinal) && end > UnknownPrefix.Length ? message[UnknownPrefix.Length..end] : null;
    }

    /// <summary>Recognizes a key that several rows share.</summary>
    /// <param name="exception">Opening error.</param>
    /// <returns>Whether another key can help.</returns>
    private static bool IsDuplicate(InvalidDataException exception) =>
        exception.Message is DuplicateKey || exception.InnerException?.Message is DuplicateKey;

    /// <summary>Opens the file again with typed columns and real keys.</summary>
    /// <param name="shapes">Tables and their fields.</param>
    /// <param name="cancellationToken">Stops opening.</param>
    /// <returns>The open file, its schema and its application tables.</returns>
    private async Task<(DatabaseFile File, DatabaseSchema Schema, IReadOnlyList<ApplicationTable> Tables)> ReopenAsync(List<ApplicationShape> shapes, CancellationToken cancellationToken)
    {
        string? problem = null;
        while (true)
        {
            var schema = new DatabaseSchema();
            var tables = new List<ApplicationTable>(shapes.Count);
            foreach (var shape in shapes)
            {
                var key = await ChooseAsync(shape, problem, cancellationToken).ConfigureAwait(false);
                tables.Add(new(shape.Name, key));
                schema = schema.Register(shape.Define(key), ApplicationRowsJson.Default.JsonElementArray);
            }

            try
            {
                return (await DatabaseFile.OpenAsync(path, schema, cancellationToken).ConfigureAwait(false), schema, tables);
            }
            catch (InvalidDataException exception) when (IsDuplicate(exception) && tables.Exists(static table => table.Key is not null))
            {
                problem = NotUnique;
            }
        }
    }

    /// <summary>Asks for the key of one table.</summary>
    /// <param name="shape">Table and its fields.</param>
    /// <param name="problem">Reason why an earlier answer could not be used, or null.</param>
    /// <param name="cancellationToken">Stops waiting for the answer.</param>
    /// <returns>The field, or null to keep every distinct row.</returns>
    private async Task<string?> ChooseAsync(ApplicationShape shape, string? problem, CancellationToken cancellationToken)
    {
        if (!shape.NeedsKey)
        {
            return null;
        }

        if (askKey is not null)
        {
            return await askKey(shape.Describe(problem), cancellationToken).ConfigureAwait(false);
        }

        return problem is null ? shape.Suggest() : null;
    }
}
