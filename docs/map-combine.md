# Map combination and membership

MAP_CONCAT accepts two or more maps. Null operands are skipped. Keys keep their first position and the final occurrence supplies the value. All null operands produce null.

MAP_CONTAINS_VALUE compares values using SQL structural equality. MAP_CONTAINS_ENTRY compares both key and value, including null entry values. Null maps propagate null. A null search key returns false for entry membership and null for value membership.

Example: SELECT map_contains_entry(map_concat(map(['a'],[1]),map(['a'],[2])),'a',2);
