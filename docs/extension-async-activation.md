# Asynchronous host activation

ActivateAsync accepts declared configuration keys and an explicit cancellation token. Only present declared keys reach the callback. Capability checks and configuration validation precede reservation. The reservation remains held until the factory finishes, including awaited rollback in its finally block. Cancellation is cooperative; factories must observe the supplied token and complete their cleanup before returning or throwing. Failures release the reservation.
