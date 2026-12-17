# Explicit scalar errors

`ERROR(message)` raises an evaluation error with the supplied message. A null message produces null. Conditional expressions evaluate only the selected branch, so an unselected error does not fail the query. `TRY(ERROR('message'))` produces null for that row.
