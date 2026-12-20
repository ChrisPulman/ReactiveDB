# Composite casts

`CAST`, `TRY_CAST`, and `::` accept recursively typed structs and maps, including outer list and fixed array dimensions:

```sql
SELECT CAST([MAP(['1'], ['2'])] AS MAP(INTEGER, INTEGER)[]);
SELECT [MAP(['1'], ['2'])]::MAP(INTEGER, INTEGER)[1];
SELECT TRY_CAST(STRUCT_PACK(a := ['1', 'bad']) AS STRUCT(a INTEGER[]));
```

Conversions apply to every non-null child. A failed child or an incompatible shape makes strict casts fail; `TRY_CAST` returns null for the entire composite. Null fields, map values, and collection elements remain null. Fixed arrays require the declared number of elements. Map keys must be non-null and unique after conversion.

Composite target declarations remain available to `DESCRIBE`, including when the result is null. Struct fields remain available for expansion and field access. Invalid target declarations fail during binding. Errors evaluating the source expression occur before conversion and propagate from `TRY_CAST`.
