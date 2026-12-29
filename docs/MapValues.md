# Ordered maps in SQL queries

Construct a map from two lists of equal length. Keys must be unique and non-null. Values may be null. Both lists keep their original order. Use `map()` for an empty map.

```sql
SELECT m['Ada'] AS score, map_contains(m, 'Kai') AS present,
       cardinality(m) AS entries, map_keys(m) AS names, map_values(m) AS scores
FROM (SELECT map(['Ada', 'Kai'], [10, NULL]) AS m) scores;
```

This returns 10 for Ada, true for Kai, and two entries. Use `map_extract_value(m, key)` or `m[key]` for a scalar. Both return null for a missing key. A lookup key of another type is converted to the key type of the map. Numbers compare by value, so `1.0` finds the key 1 and `1.5` finds nothing. A key that cannot be converted raises an error. The same rule applies to `map_contains`, `map_contains_entry`, `map_extract`, `element_at` and `switch`.

```sql
SELECT MAP {1: 'low', 2: 'high'}['2'] AS level;
-- high
```

To distinguish a missing key from a present null, use `map_contains` or inspect the result of `map_extract`.

| Expression | Result |
| --- | --- |
| `map_extract(m, 'Ada')` | `[10]` |
| `element_at(m, 'Kai')` | `[NULL]` |
| `map_extract(m, 'missing')` | `[]` |

A returned map implements `IReadOnlyList<KeyValuePair<object, object?>>`. Its C# index is a zero-based position in insertion order. SQL brackets look up the key. Mapped lists and binary buffers are copied during construction. Arbitrary mapped reference objects retain their original identity.

## Map and struct literals

Use `MAP {key: value, ...}` for ordered pairs and `{field: value, ...}` for named fields. Expressions are evaluated for each input row. A map can be empty. Keys must be unique and non-null. Struct fields accept identifiers and quoted names, and must be unique ignoring case. Double the enclosing quote to include it in a field name.

```sql
SELECT MAP {'first': 10, 'second': 20}['second'];
SELECT struct_extract({'display name': 'Ada'}, 'display name');
SELECT struct_extract(MAP {i + 1: {x: i, y: NULL}}[i + 1], 'x')
FROM (VALUES (1), (2)) v(i);
```

Map keys and values use the conversion rules of the two-list form of `map`. Struct literals use the field order and null handling of `struct_pack`.
