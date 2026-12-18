# Decimal schema metadata

Schema rows resolve precision and scale from modern decimal annotations, including files without legacy fields. Conflicting metadata, invalid precision or scale, and incompatible physical storage cause FormatException.

See https://parquet.apache.org/docs/file-format/types/logicaltypes/ for decimal storage limits.
