# Parquet document annotations

The existing caller-owned stream reader accepts flat JSON and BSON columns with logical annotations, legacy converted annotations, or matching pairs. Both require BYTE_ARRAY storage. Conflicting tags and malformed logical unions are rejected.

JSON values become validated UTF8 strings with original whitespace preserved. A JSON document containing null remains a non-null string (including the literal "null"); an absent optional value remains SQL null. Invalid UTF8 and JSON syntax raise FormatException.

BSON values remain independent owned byte arrays, including repeated dictionary values. Their contents are not parsed or converted to strings. SQL null remains null.

The format rules are specified in [Parquet Logical Types](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#embedded-types). The Apache parquet-testing document fixtures contain JSON objects, a JSON array and SQL null, and BSON objects with embedded null and SQL null.
