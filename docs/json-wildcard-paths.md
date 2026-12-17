# JSON wildcard extraction

JSON extraction functions accept array wildcards (`$[*]`) and object wildcards (`$.*`), including nested combinations such as `$.groups[*].members.*.name`. Matches retain document order and return an SQL list. Missing descendants and incompatible containers produce no matches. JSON null remains a match; text extraction converts it to SQL null.

A list of paths retains one result per path. Wildcard results remain nested lists, scalar paths retain scalar results, and null path entries remain null. JSON Pointer paths and quoted property names treat stars literally. `json_keys` applies the same wildcard selection and returns one key list per matching value.

```sql
SELECT json_extract('{"groups":[{"items":[1,2]},{"items":[3]}]}',
                    '$.groups[*].items[*]');
-- ['1', '2', '3']
```
