# Date addition

date_add(value,offset) uses the same checked arithmetic as SQL addition.

Adding integer days to a DATE returns DATE. Adding an interval to DATE promotes it to a midnight TIMESTAMP before applying months, days and elapsed microseconds. Month addition clips the day to the destination month's final valid day.

TIMESTAMP plus interval preserves timestamp kind. TIME plus interval wraps within the day. Interval plus interval combines components. Reversed operands work wherever the corresponding addition operator accepts them.

Null operands return null. Fractional day counts and timestamp-plus-integer combinations are unsupported. Out-of-range results raise range or overflow errors.

SELECT date_add(DATE '2024-01-31', INTERVAL '1 month');
