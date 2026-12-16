List functions return new read-only lists and leave their input unchanged.

- `list_sort(list [, 'ASC' | 'DESC' [, 'NULLS FIRST' | 'NULLS LAST']])` sorts ascending with nulls last by default.
- `list_reverse_sort(list [, 'NULLS FIRST' | 'NULLS LAST'])` sorts descending with nulls last by default.
- `list_distinct(list)` removes duplicates and nulls, retaining first occurrence order.
- `list_unique(list)` counts distinct non-null values.

Each function has an `array_` alias. Null operands or null ordering options return null. Invalid arity, ordering options and scalar operands are rejected. Comparisons use SQL numeric and text semantics.
