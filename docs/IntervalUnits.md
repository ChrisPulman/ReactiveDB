# Interval unit expressions

Construct calendar intervals with INTERVAL 1 DAY or INTERVAL (i+1) HOUR. Quantity expressions are bound once and evaluate for each row. Units are resolved during binding.

Supported units are year, month, week, day, hour, minute, second, millisecond and microsecond. Singular and plural spellings are case-insensitive. Calendar years become months and weeks become days. Elapsed units retain microseconds.

Signed quantities and quoted numeric quantities are accepted. Fractional seconds and milliseconds retain microseconds. Other keyword quantities truncate fractional units before scaling. Null quantities return null and overflowing components throw OverflowException.

Quoted complete text such as INTERVAL '1 day' continues to use literal parsing.
