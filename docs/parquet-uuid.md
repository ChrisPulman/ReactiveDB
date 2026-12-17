# Parquet UUID reading

UUID logical annotations on FIXED_LEN_BYTE_ARRAY(16) produce System.Guid values in network byte order. Nulls remain null. Conversion follows page decoding, including dictionary expansion. Incorrect widths, physical types, logical union payloads and legacy converted annotations fail with FormatException.

Format reference: https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#uuid
