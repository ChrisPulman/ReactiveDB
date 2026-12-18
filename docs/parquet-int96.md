# Legacy INT96 timestamps

Flat required and optional PLAIN columns and PLAIN dictionary entries decode INT96 as `DateTime` with `Kind.Unspecified`: the encoding contains no time zone. The first eight little-endian bytes contain unsigned nanoseconds within the day; the final four contain the unsigned Julian day. Julian day 2440588 is 1970-01-01.

Valid Julian days are 0 through 2147483647. Days 1721426 through 5373484 inclusive (Gregorian 0001-01-01 through 9999-12-31) retain DateTime values; days outside that calendar return a naive NanosecondTimestamp with exact Int128 epoch nanoseconds. Nanoseconds must be below 86400000000000. Invalid components, truncated values and trailing bytes throw `FormatException`. Sub-tick nanoseconds are discarded within the day (integer division by 100), including dates before the Unix epoch. No rounding or day rollover occurs. INT96 writing remains unsupported.

Wire reference: https://apache.googlesource.com/parquet-testing/+/HEAD/data/int96_timestamp_order.md

Canonical legacy signed microsecond overflow components are recovered with Int128 arithmetic only when signed nanoseconds are nonpositive, within a day and divisible by 1000, the recovered epoch microseconds fit Int64, and reencoding exactly reproduces both components. Arbitrary malformed negative components remain rejected.
