# Byte size parsing

`parse_formatted_bytes(text)` returns an unsigned 64-bit byte count. Decimal units B, KB, MB, GB, TB (including full names and single-letter aliases) and binary KiB, MiB, GiB, TiB are case insensitive. Spaces before the number and unit are optional. Fractions and exponent notation are supported; fractional bytes truncate. NULL propagates. Malformed, negative, unknown-unit and overflowing inputs fail.

Example: `SELECT parse_formatted_bytes('1.5 GiB')` returns 1610612736.
