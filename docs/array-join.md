# Array to string

`array_to_string(list, separator)` joins non-null list elements with the specified separator. `array_to_string_comma_default(list)` uses a comma. A null list, null separator, empty list, or list containing only nulls produces null.

```sql
SELECT array_to_string([1, NULL, 2], '-'); -- '1-2'
```
