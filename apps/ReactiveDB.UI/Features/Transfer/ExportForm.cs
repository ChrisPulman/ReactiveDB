// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>The part of the export forms that describes the file: its format, place and options.</summary>
internal static class ExportForm
{
    /// <summary>Format field.</summary>
    internal const string Format = "format";

    /// <summary>Destination field.</summary>
    internal const string Path = "path";

    /// <summary>Field that divides one table into several files.</summary>
    internal const string PartRows = "part-rows";

    /// <summary>Field that allows existing files to be replaced.</summary>
    internal const string Replace = "replace";

    /// <summary>Delimiter field.</summary>
    private const string Delimiter = "delimiter";

    /// <summary>Header field.</summary>
    private const string Header = "header";

    /// <summary>Field with the text for missing values.</summary>
    private const string NullText = "null-text";

    /// <summary>Date field.</summary>
    private const string TimePattern = "time-pattern";

    /// <summary>Decimal sign field.</summary>
    private const string DecimalSign = "decimal-sign";

    /// <summary>File compression field.</summary>
    private const string Compression = "compression";

    /// <summary>Parquet codec field.</summary>
    private const string ParquetCodec = "parquet-codec";

    /// <summary>Row group field.</summary>
    private const string GroupRows = "group-rows";

    /// <summary>Bloom filter field.</summary>
    private const string Filters = "filters";

    /// <summary>Checksum field.</summary>
    private const string Checksums = "checksums";

    /// <summary>Avro codec field.</summary>
    private const string AvroCodecField = "avro-codec";

    /// <summary>ORC codec field.</summary>
    private const string OrcCodec = "orc-codec";

    /// <summary>Arrow codec field.</summary>
    private const string ArrowCodec = "arrow-codec";

    /// <summary>Worksheet table field.</summary>
    private const string Table = "table";

    /// <summary>Exact numbers field.</summary>
    private const string Numbers = "numbers";

    /// <summary>JSON layout field.</summary>
    private const string Indentation = "indentation";

    /// <summary>SQL dialect field.</summary>
    private const string Dialect = "dialect";

    /// <summary>Table definition field.</summary>
    private const string Definition = "definition";

    /// <summary>Label of the fields that compress.</summary>
    private const string CompressionLabel = "Compression";

    /// <summary>Field that shows the rare options.</summary>
    private const string More = "more";

    /// <summary>Text that stands for the tab character.</summary>
    private const string Tab = "Tab";

    /// <summary>Largest row group.</summary>
    private const int LargestGroup = 1_000_000;

    /// <summary>Name of a codec.</summary>
    private const string Snappy = "Snappy";

    /// <summary>Name of a codec.</summary>
    private const string Zstandard = "Zstandard";

    /// <summary>Name of a codec.</summary>
    private const string Lz4 = "LZ4";

    /// <summary>Remark about a codec.</summary>
    private const string Fast = "Fast";

    /// <summary>Remark about a codec.</summary>
    private const string Small = "Small";

    /// <summary>Text of the choice that compresses nothing.</summary>
    private const string None = "None";

    /// <summary>Offered patterns of dates and times.</summary>
    private static readonly FormChoice[] Patterns =
    [
        new("2026-01-31 14:30:00", string.Empty, "ISO"),
        new("31/01/2026 14:30:00", "dd/MM/yyyy HH:mm:ss"),
        new("31.01.2026 14:30:00", "dd.MM.yyyy HH:mm:ss"),
        new("01/31/2026 14:30:00", "MM/dd/yyyy HH:mm:ss"),
        new("2026-01-31T14:30:00", "yyyy-MM-dd'T'HH:mm:ss"),
    ];

    /// <summary>Creates the field that selects the format.</summary>
    /// <returns>Field.</returns>
    internal static FormField CreateFormat()
    {
        var choices = new FormChoice[ExportFormat.All.Count];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = new($"{ExportFormat.All[index].Name} ({ExportFormat.All[index].Extension})", ExportFormat.All[index]);
        }

        return FormField.Choice(Format, "Format", choices);
    }

    /// <summary>Creates the fields with the options of every format. Only those of the chosen format are visible.</summary>
    /// <param name="provider">Adapter of the source, whose SQL is offered first.</param>
    /// <returns>Fields.</returns>
    internal static FormField[] CreateOptions(ProviderDialect? provider) =>
    [
        For(ExportSettings.Delimiter, FormField.EditableChoice(Delimiter, "Character between fields", FormChoice.From(",", ";", "|", Tab)) with
        {
            Default = ",",
            Validate = static values => ParseDelimiter(values.Text(Delimiter)) is null ? $"Enter one character, or {Tab}." : null,
        }),
        For(ExportSettings.Header, FormField.Check(Header, "Column names in the first row", true)),
        FormField.Check(Table, "Filter buttons and striped rows", true) with { IsVisible = static values => values.Flag(Header) && FormatOf(values).Uses(ExportSettings.Table) },
        FormField.Check(More, "More options"),
        Rare(ExportSettings.NullText, FormField.Text(NullText, "Text for missing values") with { Placeholder = "Empty" }),
        Rare(ExportSettings.Culture, FormField.Choice(TimePattern, "Dates and times", Patterns)),
        Rare(ExportSettings.Culture, FormField.Choice(DecimalSign, "Decimal numbers", new("1234.5", '.'), new("1234,5", ','))),
        Rare(ExportSettings.Compression, FormField.Choice(Compression, CompressionLabel, Compressions())),
        Rare(ExportSettings.Parquet, FormField.Choice(
            ParquetCodec,
            CompressionLabel,
            new(Snappy, ParquetCompression.Snappy, Fast),
            new(Zstandard, ParquetCompression.Zstandard, Small),
            new("gzip", ParquetCompression.Gzip),
            new("Brotli", ParquetCompression.Brotli),
            new(Lz4, ParquetCompression.Lz4Raw),
            new(None, ParquetCompression.Uncompressed))),
        Rare(ExportSettings.Parquet, FormField.Number(GroupRows, "Rows in a row group", ExportOptions.DefaultGroupRows) with
        {
            IsRequired = true,
            IsWhole = true,
            Minimum = 1,
            Maximum = LargestGroup,
            Help = "Larger groups make smaller files and need more memory.",
        }),
        Rare(ExportSettings.Parquet, FormField.Check(Filters, "Filters that find single values faster") with
        {
            Help = "Programs can skip the parts of the file that do not contain a value (Bloom filters). The file becomes larger.",
        }),
        Rare(ExportSettings.Parquet, FormField.Check(Checksums, "Checksums that reveal damage")),
        CreateAvroCompression(),
        CreateOrcCompression(),
        CreateArrowCompression(),
        Rare(ExportSettings.Numbers, FormField.Check(Numbers, "Keep decimal numbers exact", true) with
        {
            Help = "Without this option they become floating-point numbers, which more programs can read.",
        }),
        Rare(ExportSettings.Indentation, FormField.Check(Indentation, "Write each value on its own line", true)),
        For(ExportSettings.Script, FormField.Choice(
            Dialect,
            "SQL for",
            new("ReactiveDB", "ReactiveDB"),
            new(ProviderDialect.Sqlite.Name, ProviderDialect.Sqlite),
            new(ProviderDialect.PostgreSql.Name, ProviderDialect.PostgreSql),
            new(ProviderDialect.MySql.Name, ProviderDialect.MySql),
            new(ProviderDialect.SqlServer.Name, ProviderDialect.SqlServer)) with
        {
            Default = provider,
        }),
        For(ExportSettings.Script, FormField.Check(Definition, "Create the table first", true)),
    ];

    /// <summary>Creates the field that allows existing files to be replaced.</summary>
    /// <returns>Field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static FormField CreateReplace() => FormField.Check(Replace, "Replace existing files");

    /// <summary>Rejects a path without its root, because it would be completed with a folder that the user does not see.</summary>
    /// <param name="path">Entered path.</param>
    /// <returns>Problem, or null.</returns>
    internal static string? CheckPath(string path)
    {
        if (System.IO.Path.IsPathFullyQualified(path))
        {
            return null;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return $"Enter the full path, such as {System.IO.Path.Combine(home, System.IO.Path.GetFileName(path))}.";
    }

    /// <summary>Reports whether the rare options are visible.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Whether they are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasMore(FormValues values) => values.Flag(More);

    /// <summary>Gets the chosen format.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Format.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ExportFormat FormatOf(FormValues values) => values.Choice<ExportFormat>(Format) ?? ExportFormat.Csv;

    /// <summary>Gets the chosen options.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Options.</returns>
    internal static ExportOptions OptionsOf(FormValues values) => new()
    {
        Delimiter = ParseDelimiter(values.Text(Delimiter)) ?? ExportOptions.Default.Delimiter,
        HasHeader = values.Flag(Header),
        NullText = values.Text(NullText),
        TimePattern = values.Text(TimePattern),
        DecimalSign = values.Choice<char>(DecimalSign),
        Compression = values[Compression] as QueryCompression?,
        ParquetCodec = values.Choice<ParquetCompression>(ParquetCodec),
        GroupRows = (int)values.Whole(GroupRows, ExportOptions.DefaultGroupRows),
        HasFilters = values.Flag(Filters),
        HasChecksums = values.Flag(Checksums),
        AvroCodec = values.Choice<AvroCodec>(AvroCodecField),
        OrcCodec = values.Choice<OrcCompression>(OrcCodec),
        ArrowCodec = values.Choice<ArrowIpcCompression>(ArrowCodec),
        IsTable = values.Flag(Table),
        KeepsNumbers = values.Flag(Numbers),
        IsIndented = values.Flag(Indentation),
        Provider = values.Choice<ProviderDialect>(Dialect),
        HasDefinition = values.Flag(Definition),
        PartRows = values.Whole(PartRows),
    };

    /// <summary>Gives a path the extension of the format and compression.</summary>
    /// <param name="path">Path that the user chose, with or without an extension.</param>
    /// <param name="values">Values of the form.</param>
    /// <returns>Path.</returns>
    internal static string WithExtension(string path, FormValues values)
    {
        var format = FormatOf(values);
        var extension = format.Extension;
        if (format.Uses(ExportSettings.Compression) && values[Compression] is QueryCompression compression)
        {
            extension += compression is QueryCompression.GZip ? ".gz" : ".zst";
        }

        if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        // Only a known extension is replaced, because other text after a period belongs to the name.
        var isKnown = FileCompression.Method(path) is not null || ExportFormat.ForPath(path) is not null;
        return $"{(isKnown ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path) ?? string.Empty, FileCompression.Stem(path)) : path)}{extension}";
    }

    /// <summary>Suggests the folder of the latest export, or the folder of the source.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Path.</returns>
    internal static string Folder(AppShell shell, IDataSession session)
    {
        // An export creates missing folders, so a removed folder or an unplugged drive must not be suggested.
        if (shell.Settings.State.Value.TransferFolder is { Length: > 0 } last && Directory.Exists(last))
        {
            return last;
        }

        return System.IO.Path.IsPathRooted(session.Location)
            ? System.IO.Path.GetDirectoryName(session.Location) ?? session.Location
            : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    /// <summary>Reads the delimiter.</summary>
    /// <param name="text">Text of the field.</param>
    /// <returns>Character, or null when the text is not one character.</returns>
    private static char? ParseDelimiter(string text)
    {
        if (text.Equals(Tab, StringComparison.OrdinalIgnoreCase))
        {
            return '\t';
        }

        return text is [var character] && character is not ('"' or '\r' or '\n') ? character : null;
    }

    /// <summary>Shows a field only for formats that use it.</summary>
    /// <param name="setting">Option of the field.</param>
    /// <param name="field">Field.</param>
    /// <returns>Field that hides itself.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField For(ExportSettings setting, FormField field) => field with { IsVisible = values => FormatOf(values).Uses(setting) };

    /// <summary>Shows a field only for formats that use it, and only with the rare options.</summary>
    /// <param name="setting">Option of the field.</param>
    /// <param name="field">Field.</param>
    /// <returns>Field that hides itself.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField Rare(ExportSettings setting, FormField field) => field with { IsVisible = values => HasMore(values) && FormatOf(values).Uses(setting) };

    /// <summary>Creates the field for the compression of Avro files.</summary>
    /// <returns>Field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField CreateAvroCompression() =>
        Rare(ExportSettings.Avro, FormField.Choice(
            AvroCodecField,
            CompressionLabel,
            new("Deflate", AvroCodec.Deflate),
            new(Snappy, AvroCodec.Snappy, Fast),
            new(Zstandard, AvroCodec.Zstandard, Small),
            new(None, AvroCodec.None)));

    /// <summary>Creates the field for the compression of Orc files.</summary>
    /// <returns>Field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField CreateOrcCompression() =>
        Rare(ExportSettings.Orc, FormField.Choice(
            OrcCodec,
            CompressionLabel,
            new(Zstandard, OrcCompression.Zstandard, Small),
            new("zlib", OrcCompression.Zlib),
            new(Snappy, OrcCompression.Snappy, Fast),
            new(Lz4, OrcCompression.Lz4),
            new(None, OrcCompression.None)));

    /// <summary>Creates the field for the compression of Arrow files.</summary>
    /// <returns>Field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static FormField CreateArrowCompression() =>
        Rare(ExportSettings.Arrow, FormField.Choice(
            ArrowCodec,
            CompressionLabel,
            new(None, ArrowIpcCompression.None, "For every program"),
            new(Lz4, ArrowIpcCompression.Lz4, Fast),
            new(Zstandard, ArrowIpcCompression.Zstandard, Small)));

    /// <summary>Lists the compressions that this version of the application can write.</summary>
    /// <returns>Choices.</returns>
    private static FormChoice[] Compressions()
    {
        FormChoice[] common = [new(None, None), new("gzip (.gz)", QueryCompression.GZip)];
        return NativeMaintenance.HasZstandard ? [.. common, new("Zstandard (.zst)", QueryCompression.Zstandard)] : common;
    }
}
