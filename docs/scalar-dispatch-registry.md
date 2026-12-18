# Scalar dispatch snapshots

The internal ScalarDispatchRegistry maps exported names and exact ordered CLR argument types to captured BoundScalarFunction implementations. Names and parameter identifiers compare ordinally without case. Return types, parameter names and defaults do not distinguish overload identities.

Register validates the entire batch before returning a new immutable snapshot. Duplicate signatures within a batch and supplied reserved built-in signatures always fail. Explicit replacement permits replacing an existing extension signature while previously captured registries continue calling their original delegates.

Invocation accepts positional values followed by named values, aligns them by parameter name and fills omitted trailing defaults. Names and values must have equal lengths. Unknown names, duplicate assignments, positional arguments after named arguments, invalid arity and non-exact boxed types fail resolution. Unknown NULL matches every argument type and causes an ambiguity error when more than one overload accepts the call.

The captured binding enforces strict NULL policy, delegate result types and cancellation. The registry is binder infrastructure; SQL parser and database registration integration are intentionally future work.
