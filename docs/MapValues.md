# Ordered maps in SQL queries

Construct a map from two lists of equal length. Keys must be unique and non-null. Values may be null. Both lists keep their original order. Use `map()` for an empty map.

```sql
SELECT m['Ada'] AS score, map_contains(m, 'Kai') AS present,
       cardinality(m) AS entries, map_keys(m) AS names, map_values(m) AS scores
FROM (SELECT map(['Ada', 'Kai'], [10, NULL]) AS m) scores;
```

This returns 10 for Ada, true for Kai, and two entries. Use `map_extract_value(m, key)` or `m[key]` for a scalar. Both return null for a missing key. To distinguish a missing key from a present null, use `map_contains` or inspect the result of `map_extract`.

| Expression | Result |
| --- | --- |
| `map_extract(m, 'Ada')` | `[10]` |
| `element_at(m, 'Kai')` | `[NULL]` |
| `map_extract(m, 'missing')` | `[]` |

A returned map implements `IReadOnlyList<KeyValuePair<object, object?>>`. Its C# index is a zero-based position in insertion order. SQL brackets look up the key. Mapped lists and binary buffers are copied during construction. Arbitrary mapped reference objects retain their original identity.

Map values are currently query results. Persistent map columns and map literal syntax with braces remain unsupported.
