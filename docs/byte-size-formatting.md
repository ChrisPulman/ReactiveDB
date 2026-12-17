# Formatting byte sizes

`format_bytes(bytes)` and its alias `formatReadableSize(bytes)` format signed byte counts using binary units. Values below 1024 use bytes; larger values use KiB through PiB and truncate to one decimal place. Null inputs return null.

For example, `format_bytes(16000)` returns `15.6 KiB` and `formatReadableSize(-1)` returns `-1 byte`.
