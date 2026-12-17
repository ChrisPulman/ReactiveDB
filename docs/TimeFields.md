# Time fields and subseconds

date_part and date_trunc accept TIME values for hour, minute, second, millisecond and microsecond units. Truncation returns a TimeOnly with finer fields discarded.

Millisecond and microsecond extraction includes the full second within the minute. For example, microsecond(TIME '12:34:56.123456') returns 56123456. Singular/plural forms and ms/us aliases are accepted by date_part and date_trunc.

DATE and TIMESTAMP also support subsecond units. Dates contain zero elapsed fields and retain their date type on truncation. Timestamp kind is preserved. TIME calendar fields raise FormatException. Null operands propagate null.
