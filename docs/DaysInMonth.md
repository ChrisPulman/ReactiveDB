# Month lengths and case aliases

`days_in_month(value)` returns the number of days in the Gregorian month for a DATE, TIMESTAMP, or TIMESTAMPTZ. Timestamp-with-time-zone values use UTC calendar fields. Null returns null; unsupported values and incorrect argument counts are rejected.

```sql
SELECT days_in_month(DATE '1900-02-01'), days_in_month(DATE '2000-02-01');
-- 28, 29
```

`lcase(value)` and `ucase(value)` are aliases for `lower(value)` and `upper(value)`, respectively, and use the same invariant case conversion and null handling.
