# Legacy INT96 timestamps

Flat required and optional PLAIN columns and PLAIN dictionary entries decode INT96 as `DateTime` with `Kind.Unspecified`: the encoding contains no time zone. The first eight little-endian bytes contain unsigned nanoseconds within the day; the final four contain the unsigned Julian day. Julian day 2440588 is 1970-01-01.

Supported Julian days are 1721426 through 5373484 inclusive (Gregorian 0001-01-01 through 9999-12-31). Nanoseconds must be below 86400000000000. Invalid components, truncated values and trailing bytes throw `FormatException`. Sub-tick nanoseconds are discarded within the day (integer division by 100), including dates before the Unix epoch. No rounding or day rollover occurs. INT96 writing remains unsupported.

Wire reference: https://apache.googlesource.com/parquet-testing/+/HEAD/data/int96_timestamp_order.md
