# Calendar parts

`date_part(unit, value)` (`datepart`) extracts an integer field. `date_trunc(unit, value)` (`datetrunc`) clears smaller fields, retaining the input DATE or TIMESTAMP type and timestamp kind.

Units are year, quarter, month, day, hour, minute and second; case and plural forms are accepted. Quarters begin in January, April, July and October. DATE time fields are zero. Null operands return null. Unknown units, incorrect arity and non-date operands raise FormatException. No timezone conversion is performed.

```sql
SELECT date_part('quarter', DATE '2024-08-19');
SELECT date_trunc('month', TIMESTAMP '2024-08-19 14:35:47');
```
