# Reader-bound CSV queries

Call reader.QueryCsvAsync(sql, options, schema, cancellationToken). The first record supplies column names. The explicit schema maps column names to conversion delegates; null fields bypass conversion. This keeps ingestion streaming and avoids reflection. The caller owns the reader.

The SQL source must be read_csv('input'). This API opens no paths. SELECT expressions, filters, aggregates and ordering use the existing query engine. Delimiter, quoting and null-versus-empty behavior follow CsvOptions and CsvDictionaries. Schema columns must exist in the header; conversion exceptions propagate.
