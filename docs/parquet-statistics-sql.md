# Column statistics SQL

Query caller-owned streams with SELECT * FROM parquet_metadata('input').
Counts and exactness flags preserve SQL null when absent, including the distinction from zero and false.
column_id identifies the zero based position in each row group; encodings lists stored encoding identifiers.
stats_min and stats_max decode legacy bounds; stats_min_value and stats_max_value decode effective modern bounds with legacy fallback.
Decoding requires a matching flat schema and physical type. Supported logical annotations use the ordinary reader conversions.
Unsupported or invalid representations produce SQL null. No pages are decoded.
The corresponding stats_min_raw, stats_max_raw, stats_min_value_raw and stats_max_value_raw retain immutable bytes, distinguishing absent from empty.
Existing metadata constructor and deconstruction signatures are preserved.
