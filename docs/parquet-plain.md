# Parquet PLAIN codec

Internal managed ParquetPlain.Encode and Decode support BOOLEAN, INT32, INT64, FLOAT, DOUBLE, BYTE_ARRAY and FIXED_LEN_BYTE_ARRAY. Values use exact CLR types bool, int, long, float, double and byte[]. Nulls belong to definition levels and are rejected here. Fixed arrays require a positive schema width.

Boolean bits are packed least significant first; integers, IEEE floating bits and byte array length prefixes use little endian. Decode requires the exact non-null count and rejects truncated payloads, negative lengths, invalid fixed widths and trailing bytes. Unused boolean padding bits are ignored. The codec handles value payloads only; page metadata, levels and compression are separate concerns.

Wire specification: https://parquet.apache.org/docs/file-format/data-pages/encodings/
