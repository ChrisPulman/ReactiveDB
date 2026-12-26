// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB;

namespace Smoke;

/// <summary>Checks application value types in the Native AOT package consumer.</summary>
internal static class ExtensionCodecChecks
{
    /// <summary>Restores values from the journal and a checkpoint, then opens the file without the codec.</summary>
    /// <returns>Completion of codec verification.</returns>
    internal static async Task VerifyAsync()
    {
        var directory = Directory.CreateTempSubdirectory("reactivedb-extension-codec-");
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "codec.dbrx");
            var schema = new DatabaseSchema().RegisterCodec(new ExtensionTagCodec());
            await using (var file = await DatabaseFile.OpenAsync(path, schema, token).ConfigureAwait(false))
            {
                _ = await file.ExecuteSqlAsync("CREATE TABLE tagged (id INTEGER PRIMARY KEY, tag app_tag, tags app_tag[])", token).ConfigureAwait(false);
                _ = await file.ExecuteSqlAsync("INSERT INTO tagged VALUES (1, '#one', ['#two', NULL])", token).ConfigureAwait(false);
            }

            await RequireTagsAsync(path, schema, checkpoint: true).ConfigureAwait(false);
            await RequireUnavailableAsync(path).ConfigureAwait(false);
            await RequireTagsAsync(path, schema, checkpoint: false).ConfigureAwait(false);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Reads scalar and nested values with the codec.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="schema">Registered codec.</param>
    /// <param name="checkpoint">Whether to write a checkpoint afterwards.</param>
    /// <returns>Completion of the read.</returns>
    /// <exception cref="InvalidOperationException">A value is missing or changed.</exception>
    private static async Task RequireTagsAsync(string path, DatabaseSchema schema, bool checkpoint)
    {
        var token = CancellationToken.None;
        await using var file = await DatabaseFile.OpenAsync(path, schema, token).ConfigureAwait(false);
        var row = await file.Current.QuerySql("SELECT tag, CAST(tags[1] AS VARCHAR) AS nested FROM tagged WHERE tag = app_tag '#one'", token).SingleAsync(token).ConfigureAwait(false);
        if (row["tag"] is not ExtensionValue { Value: "one", Version: 1 } || row["nested"] is not "#two")
        {
            throw new InvalidOperationException("Extension codec SQL smoke failed.");
        }

        if (checkpoint)
        {
            await file.CheckpointAsync(token).ConfigureAwait(false);
        }
    }

    /// <summary>Opens, changes and compacts the file without the codec.</summary>
    /// <param name="path">Database file.</param>
    /// <returns>Completion of the check.</returns>
    /// <exception cref="InvalidOperationException">The value could be read or the error did not name the codec.</exception>
    private static async Task RequireUnavailableAsync(string path)
    {
        var token = CancellationToken.None;
        await using var file = await DatabaseFile.OpenAsync(path, new(), token).ConfigureAwait(false);
        var row = await file.Current.QuerySql("SELECT id, tag FROM tagged", token).SingleAsync(token).ConfigureAwait(false);
        string? missing = null;
        try
        {
            _ = row["tag"];
        }
        catch (ExtensionCodecUnavailableException error)
        {
            missing = error.CodecName;
        }

        if (row["id"] is not 1 || missing != "app_tag")
        {
            throw new InvalidOperationException("Unavailable extension codec smoke failed.");
        }

        await file.CheckpointAsync(token).ConfigureAwait(false);
    }
}
