# Static extension command parsing

The internal SqlExtensionCommand.TryParse method recognizes INSTALL, LOAD,
INSTALL AND LOAD, FORCE INSTALL, and FORCE INSTALL AND LOAD. It returns false
for unrelated SQL and provides the extension name and requested operations.

Single and double quoted names are decoded before validation. Only ASCII
letters followed by letters, digits, or underscores are accepted. Paths, URLs,
repository clauses, version clauses, and executable payloads raise
NotSupportedException with the DynamicExtensionUnsupported diagnostic.
Malformed syntax raises FormatException. SQL comments, including nested block
comments, are trivia outside quoted text.

This parser performs no installation, registration, dispatch, or dynamic loading.
