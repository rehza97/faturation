# Facturation.Contracts - messages between App and Service

**Purpose:** the plain request and response types the screens and the service exchange. Think of it as the vocabulary of the pipe.

**Depends on:** nothing. **Used by:** App, Service.

## Rules
- Types here are **data only**: properties, no methods that decide anything.
- Every request that changes data carries a `CommandId` (GUID) so retrying is safe.
- Results carry either the data or an error code - never an exception across the pipe.
- Adding or changing a message is an interface change: bump the RPC version and note it in the release.

(Empty until phase P1 adds the first messages: sign-in and catalogue.)
