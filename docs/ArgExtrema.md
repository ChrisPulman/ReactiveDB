# Associated values at extrema

`arg_min(argument, value)` returns the argument from the first row with the lowest value. `arg_max` selects the highest value. Rows with null arguments or comparison values are ignored. `arg_min_null` and `arg_max_null` retain null arguments and still ignore null comparison values.

Aliases are `argmin`, `min_by`, `argmax` and `max_by`. The ordinary functions accept a positive third argument to return a list of up to that many results in extreme-first order. An aggregate-local `ORDER BY` resolves equal comparison values. These functions support grouping, filters, distinct pairs and window frames.

```sql
SELECT arg_min(name, price), arg_max(name, price, 2) FROM products;
```
