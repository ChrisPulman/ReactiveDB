# Calendar names and month ends

`dayname(date)` and `monthname(date)` return English names. `last_day(date)` returns a DATE for the final day of the month. Each function accepts a DATE or TIMESTAMP and returns null for null input.

```sql
SELECT dayname(DATE '2024-02-29'), monthname(DATE '2024-02-29'), last_day(DATE '2024-02-01');
-- Thursday, February, 2024-02-29
```
