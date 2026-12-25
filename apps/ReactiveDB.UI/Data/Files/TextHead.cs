// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Unicode;

namespace ReactiveDB.UI.Data.Files;

/// <summary>Reads the first lines of a text file and recognizes its encoding.</summary>
internal static class TextHead
{
    /// <summary>Lines examined.</summary>
    internal const int Lines = 100;

    /// <summary>Bytes examined.</summary>
    private const int Bytes = 64 * 1024;

    /// <summary>Character that never occurs in data, used to read whole lines as one field.</summary>
    private const char Unused = '\uE000';

    /// <summary>Another character that never occurs in data, used as the quote.</summary>
    private const char UnusedQuote = '\uE001';

    /// <summary>Gets the decoder of an encoding.</summary>
    /// <param name="encoding">Encoding.</param>
    /// <returns>The decoder.</returns>
    internal static Encoding Decoder(TextEncoding encoding) => encoding switch
    {
        TextEncoding.Utf16 => Encoding.Unicode,
        TextEncoding.Windows => CodePagesEncodingProvider.Instance.GetEncoding("windows-1252")!,
        _ => Encoding.UTF8,
    };

    /// <summary>Creates the options of the plain CSV reader.</summary>
    /// <param name="options">How the text is read.</param>
    /// <returns>The options.</returns>
    internal static CsvOptions Csv(TextOptions options) => new(options.Delimiter, options.Quote, options.NullText, options.Escape ?? options.Quote);

    /// <summary>Reads the beginning of a file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Complete lines and their encoding.</returns>
    internal static async Task<(string Text, TextEncoding Encoding)> ReadAsync(string path, CancellationToken cancellationToken)
    {
        if (FileCompression.Method(path) is QueryCompression.Zstandard)
        {
            return (await QueryAsync(path, cancellationToken).ConfigureAwait(false), TextEncoding.Utf8);
        }

        var buffer = new byte[Bytes];
        await using var stream = FileCompression.Open(path);
        var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, false, cancellationToken).ConfigureAwait(false);
        var isComplete = count < buffer.Length;
        var encoding = Recognize(buffer.AsSpan(0, count), isComplete);
        using var reader = new StreamReader(new MemoryStream(buffer, 0, count), Decoder(encoding), true);
        var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);

        // The last line can be cut anywhere.
        var end = isComplete ? -1 : text.LastIndexOf('\n');
        return (end < 0 ? text : text[..(end + 1)], encoding);
    }

    /// <summary>Recognizes an encoding.</summary>
    /// <param name="bytes">Beginning of the file.</param>
    /// <param name="isComplete">Whether this is the whole file.</param>
    /// <returns>The encoding. Text that is not valid UTF-8 is treated as Windows text.</returns>
    private static TextEncoding Recognize(ReadOnlySpan<byte> bytes, bool isComplete)
    {
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..])
        {
            return TextEncoding.Utf16;
        }

        Span<char> characters = stackalloc char[Lines];
        var status = OperationStatus.DestinationTooSmall;
        while (status is OperationStatus.DestinationTooSmall)
        {
            status = Utf8.ToUtf16(bytes, characters, out var read, out _, false, isComplete);
            bytes = bytes[read..];
        }

        return status is OperationStatus.InvalidData ? TextEncoding.Windows : TextEncoding.Utf8;
    }

    /// <summary>Reads the first lines through the engine, which removes compression that the runtime does not know.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Complete lines.</returns>
    private static async Task<string> QueryAsync(string path, CancellationToken cancellationToken)
    {
        var file = FilePattern.Literal(Path.GetFileName(path));
        var options = $"delim = '{Unused}', quote = '{UnusedQuote}', header = false, all_varchar = true";
        var sql = string.Create(CultureInfo.InvariantCulture, $"SELECT * FROM read_csv({file}, {options}) LIMIT {Lines}");
        var text = new StringBuilder();
        await foreach (var row in new Database().Current.QueryFilesSqlAsync(sql, Path.GetDirectoryName(path)!, cancellationToken).ConfigureAwait(false))
        {
            foreach (var value in row.Values)
            {
                _ = text.Append(value as string).Append('\n');
            }
        }

        return text.ToString();
    }
}
