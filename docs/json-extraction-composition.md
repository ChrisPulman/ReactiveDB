# JSON extraction composition

`json_extract`, its alias `json_extract_path`, and `json_value` retain the JSON declaration through derived projections, including missing values and SQL NULL. Constructors embed their results as documents. `json_value` returns SQL NULL for objects and arrays.

The operator `->` is `json_extract` and `->>` is `json_extract_string`. The right operand is a member name, an array position, a path or a list of paths. Both operators bind weaker than arithmetic and `||`, and stronger than comparisons. Use parentheses to continue with another operator, or to use an arrow in `ORDER BY`. Inside a lambda, the first `->` separates the parameter from the body.

```sql
SELECT '{"device":{"tags":["a","b"]}}' -> 'device' -> 'tags' ->> 0 AS tag,
       '{"state":"on"}' ->> 'state' = 'on' AS active,
       ('{"state":"on"}' ->> 'state') || '!' AS label;
-- a, true, on!
```

Text extraction retains VARCHAR and existence checks retain BOOLEAN. Path lists and wildcard selections produce lists of the corresponding element type. JSON constructors embed declared JSON list elements without interpreting ordinary VARCHAR strings as documents.

```sql
SELECT typeof(v), json_array(v)
FROM (SELECT json_extract('{"a":[1,true]}', '$.a[*]') AS v) t;
-- JSON[], [[1,true]]
```
