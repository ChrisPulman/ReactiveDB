# Reference schema annotations

Schema inspection preserves FILE (logical union tag 19) and FINITE_VECTOR (tag 20), including the vector length in its logical label. These annotations describe groups; they do not enable row conversion.

FILE validates its optional named fields and their physical representations. FINITE_VECTOR requires a positive element count and the canonical three-level list structure with required elements. Malformed shapes fail with FormatException.

The format is defined by the [Apache logical type specification](https://github.com/apache/parquet-format/blob/master/LogicalTypes.md).
