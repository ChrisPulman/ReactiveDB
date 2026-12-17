# JSON aggregation

JSON_GROUP_ARRAY(value) includes null values as JSON null and preserves input order. JSON_GROUP_OBJECT(key, value) includes null values, preserves duplicate keys and input order, and rejects null keys. Both return SQL null for empty input. DISTINCT, aggregate ORDER BY and FILTER modifiers are rejected. Order the source rows to control serialization order.
