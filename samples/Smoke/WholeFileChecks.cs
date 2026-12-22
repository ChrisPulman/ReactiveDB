// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks bounded whole-file readers in the published Windows Native AOT consumer.</summary>
internal static class WholeFileChecks
{
    /// <summary>Maximum bytes accepted by the smoke file readers.</summary>
    private const int MaximumBytes = 128;

    /// <summary>Exact text content shared by the text and binary checks.</summary>
    private const string Content = "hello";

    /// <summary>Verifies text, binary and JSON object file readers with explicit host limits.</summary>
    /// <returns>Completion of whole-file verification.</returns>
    internal static async Task VerifyAsync()
    {
        var root = Directory.CreateTempSubdirectory("reactivedb-whole-file-");
        var token = CancellationToken.None;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "note.txt"), Content, token).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "objects.json"), "[{\"id\":1},{\"id\":2}]", token).ConfigureAwait(false);
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "objects.ndjson"), "{\"id\":1}\n{\"id\":2}\n", token).ConfigureAwait(false);
            var database = new Database { FileTransferRoot = root.FullName };
            var options = new FileQueryOptions(MaximumBytes);
            await VerifyContentAsync(database, options).ConfigureAwait(false);
            await VerifyObjectsAsync(database, options, "read_json_objects('objects.json')").ConfigureAwait(false);
            await VerifyObjectsAsync(database, options, "read_ndjson_objects('objects.ndjson')").ConfigureAwait(false);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Checks portable names, exact bytes and typed file metadata.</summary>
    /// <param name="database">Host-rooted database.</param>
    /// <param name="options">Explicit file size budget.</param>
    /// <returns>Completion of content verification.</returns>
    /// <exception cref="InvalidOperationException">Content or metadata is incorrect.</exception>
    private static async Task VerifyContentAsync(Database database, FileQueryOptions options)
    {
        const long expectedSize = 5L;
        var text = await database.QueryFilesSqlAsync("SELECT * FROM read_text('note.txt')", options, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        var binary = await database.QueryFilesSqlAsync("SELECT content FROM read_blob('note.txt')", options, CancellationToken.None).SingleAsync().ConfigureAwait(false);
        if (text["content"] is not Content || text["filename"] is not "note.txt" || text["size"] is not expectedSize
            || text["last_modified"] is not DateTimeOffset modified || modified.Offset != TimeSpan.Zero
            || binary["content"] is not Blob blob || !blob.Bytes.SequenceEqual("hello"u8))
        {
            throw new InvalidOperationException("Whole-file content smoke failed.");
        }
    }

    /// <summary>Checks that JSON array and line readers each retain whole object text.</summary>
    /// <param name="database">Host-rooted database.</param>
    /// <param name="options">Explicit file size budget.</param>
    /// <param name="source">JSON reader invocation.</param>
    /// <returns>Completion of JSON verification.</returns>
    /// <exception cref="InvalidOperationException">The JSON objects differ from the source.</exception>
    private static async Task VerifyObjectsAsync(Database database, FileQueryOptions options, string source)
    {
        const int expectedCount = 2;
        var rows = await database.QueryFilesSqlAsync($"SELECT json FROM {source}", options, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (rows.Length != expectedCount || rows[0]["json"] is not "{\"id\":1}" || rows[1]["json"] is not "{\"id\":2}")
        {
            throw new InvalidOperationException("Whole-file JSON objects smoke failed.");
        }
    }
}
