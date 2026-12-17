# Time buckets

time_bucket(width,value [, alignment]) truncates DATE or TIMESTAMP values onto an interval grid. Widths must be positive and contain either calendar months alone or a fixed duration expressed in days and microseconds.

Month grids default to January 1, 2000. Fixed grids default to Monday, January 3, 2000. Buckets before the origin round down.

The optional alignment is a date/timestamp origin or a symbolic interval offset. Month origins align by year and month. Offsets are subtracted before bucketing and added afterward.

Results preserve DATE or TIMESTAMP type and timestamp kind. Null operands return null. Invalid widths and unsupported temporal types raise FormatException. Boundaries outside the supported date range raise range errors.
