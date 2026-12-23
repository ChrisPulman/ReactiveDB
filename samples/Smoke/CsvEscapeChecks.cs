// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB;

namespace Smoke;

/// <summary>Checks custom CSV escaping through the published Native AOT stream and SQL APIs.</summary>
internal static class CsvEscapeChecks
{
    /// <summary>Payload containing the quote, escape and delimiter characters.</summary>
    private const string Payload = "a|b!c;d";

    /// <summary>Unquoted CSV null marker.</summary>
    private const string NullMarker = "NA";

    /// <summary>Round trips custom-escaped fields and distinguishes nulls from literal marker text.</summary>
    /// <returns>Completion of CSV escape verification.</returns>
    /// <exception cref="InvalidOperationException">A written record or SQL-decoded field is incorrect.</exception>
    internal static async Task VerifyAsync()
    {
        const long writtenRows = 4L;
        const int expectedRows = 3;
        const int finalPosition = 2;
        var options = new CsvOptions(';', '|', NullMarker, '!');
        string?[][] input = [["id", "text"], ["1", Payload], ["2", null], ["3", NullMarker]];
        await using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var written = await Csv.WriteAsync(input.ToAsyncEnumerable(), writer, options, CancellationToken.None).ConfigureAwait(false);
        using var reader = new StringReader(writer.ToString());
        const string query = "SELECT id, text FROM read_csv('input', header=true, delim=';', quote='|', escape='!', nullstr='NA', "
            + "columns={'id':'INTEGER','text':'VARCHAR'}) ORDER BY id";
        var rows = await reader.QueryCsvAutoAsync(query, CancellationToken.None).ToArrayAsync().ConfigureAwait(false);
        if (written != writtenRows || rows.Length != expectedRows || rows[0]["id"] is not 1
            || rows[0]["text"] is not Payload || rows[1]["text"] is not null || rows[finalPosition]["text"] is not NullMarker)
        {
            throw new InvalidOperationException("Custom CSV escape SQL smoke failed.");
        }
    }
}
