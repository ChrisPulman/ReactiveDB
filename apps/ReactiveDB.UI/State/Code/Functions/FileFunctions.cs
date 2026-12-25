// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code.Functions;

/// <summary>Describes the functions that read files, which the catalog of ReactiveDB does not list. The lines have the form of <see cref="NativeFunctions"/>.</summary>
internal static class FileFunctions
{
    /// <summary>Descriptions, below a line that names the category.</summary>
    internal const string Text = $$"""
        #{{CodeFunction.Files}}
        read_csv(file, header, delim, columns, ...) -> TABLE|Reads CSV files. The name can have wildcards such as sales/*.csv.|SELECT * FROM read_csv('sales.csv', delim = ',', header = true)
        read_csv_auto(file, ...) -> TABLE|Reads CSV files, like read_csv.|SELECT * FROM read_csv_auto('sales.csv')
        read_json(file, ...) -> TABLE|Reads JSON files.|SELECT * FROM read_json('orders.json')
        read_json_auto(file, ...) -> TABLE|Reads JSON files, like read_json.|SELECT * FROM read_json_auto('orders.json')
        read_ndjson(file, ...) -> TABLE|Reads JSON Lines files, which have one object in each line.|SELECT * FROM read_ndjson('events.jsonl')
        read_ndjson_auto(file, ...) -> TABLE|Reads JSON Lines files, like read_ndjson.|SELECT * FROM read_ndjson_auto('events.jsonl')
        read_json_objects(file, ...) -> TABLE|Reads JSON files with one whole object in each row.|SELECT json FROM read_json_objects('orders.json')
        read_ndjson_objects(file, ...) -> TABLE|Reads JSON Lines files with one whole object in each row.|SELECT json FROM read_ndjson_objects('events.jsonl')
        read_parquet(file, filename, ...) -> TABLE|Reads Parquet files. With filename = true, a column names the file of each row.|SELECT * FROM read_parquet('*.parquet', filename = true)
        parquet_scan(file, ...) -> TABLE|Reads Parquet files, like read_parquet.|SELECT * FROM parquet_scan('history.parquet')
        read_text(file) -> TABLE|Reads the whole text of files, one row for each.|SELECT filename, content FROM read_text('*.txt')
        read_blob(file) -> TABLE|Reads the bytes of files, one row for each.|SELECT filename, size FROM read_blob('*.txt')
        glob(pattern) -> TABLE|Lists the files whose names match. ** stands for any folders.|SELECT file FROM glob('**/*.csv')
        """;
}
