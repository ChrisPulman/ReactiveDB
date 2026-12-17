# JSON transformation structs

JSON_TRANSFORM and its aliases return read-only SQL structs, including objects nested in lists. Field spelling and declaration order are preserved; access is case insensitive. Missing fields and JSON null become SQL null. Target structures reject duplicate field names ignoring case, including nested targets.
