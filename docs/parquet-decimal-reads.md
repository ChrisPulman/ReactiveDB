# Decimal reads

Parquet.ReadAsync returns System.Decimal for DECIMAL annotations over INT32, INT64, BYTE_ARRAY and FIXED_LEN_BYTE_ARRAY. Binary integers use signed big-endian two's complement; the declared scale determines the decimal point. Nulls remain null.

Legacy converted annotations and modern logical annotations must agree when both occur. Invalid precision, scale, physical combinations, precision violations, overflow and values requiring rounding throw FormatException. Trailing decimal zeroes may be removed to preserve an otherwise exact value within CLR decimal capacity. A valid value that still exceeds CLR decimal capacity, such as 38 significant digits or a scale above 28, is returned as an [`ExactDecimal`](Queries.md#exact-decimal-values) with the declared scale instead of raising an error.

Fixtures are embedded verbatim from the independent Apache parquet-testing data collection (int32_decimal.parquet, int64_decimal.parquet, byte_array_decimal.parquet and fixed_length_decimal.parquet). Metadata follows the [format logical type specification](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md#decimal).

Declared precision is limited to 38 digits. Significant binary integers are limited to 16 signed bytes before BigInteger allocation; redundant leading sign extension remains supported. Precision limits are precomputed once per column and compared as integers; scale normalization is bounded by the supported precision.
