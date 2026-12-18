# JSON extraction composition

`json_extract`, its alias `json_extract_path`, and `json_value` retain the JSON declaration through derived projections, including missing values and SQL NULL. Constructors embed their results as documents. `json_value` returns SQL NULL for objects and arrays.

Text extraction retains VARCHAR and existence checks retain BOOLEAN. Path lists and wildcard selections produce lists of the corresponding element type. JSON constructors embed declared JSON list elements without interpreting ordinary VARCHAR strings as documents.

```sql
SELECT typeof(v), json_array(v)
FROM (SELECT json_extract('{"a":[1,true]}', '$.a[*]') AS v) t;
-- JSON[], [[1,true]]
```
