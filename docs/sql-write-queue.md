# SQL write queue

Share one SqlWriteQueue around a Database or DatabaseFile to serialize its writers. Capacity bounds waiting commands; admission waits asynchronously when full. Commands run once in admission order, and errors affect only their own result. Cancellation is checked before execution. DisposeAsync stops admission and drains accepted commands. The caller retains ownership of the underlying database. Avoid independent writers when serialized commits are required.
