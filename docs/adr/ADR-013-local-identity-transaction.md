# ADR 013: Transactional provisioning and audit

**Status:** Accepted for the modular monolith.

**Context:** Consuming a one-use challenge, provisioning a customer and recording a session cannot leave an orphan identity on failure. Administrative mutations must not silently lose their audit records.

**Decision:** Use an async ambient read-committed transaction in the host, identical Npgsql connection settings and sequential module-owned contexts. Buffer HTTP output until disposal commits. An uncaught failure rolls back; expected failures may intentionally commit counters and audit events. Validate before mutating and throw if a required write fails after other state has changed. Provision through an Identity-owned port implemented in Customers. Persist synthetic document bytes and references in the same PostgreSQL transaction.

**Alternatives:** A durable provisioning saga and object-store cleanup worker would be necessary across separate services but add failure modes now. Direct context sharing breaks ownership.

**Consequences:** Never parallelize module database calls inside this scope or suppress enlistment. No distributed transaction or remote call belongs here. Bounded request and download sizes limit buffering. Extraction requires a durable recovery design.

**SMS submission boundary:** OTP request and resend use their own local reservation transaction rather than the host transaction. SMS.ir is called only after the reservation commits and before a separate activation transaction. Unknown outcomes are not replayed. Verification, consumption and provisioning still share the host transaction.

**References:** `BrowserSecurity.cs`, `DeveloperCommands.cs`, `Identity/RY.Identity/Contracts/Customers.cs`, `Audit/RY.Audit/Contracts/IAuditWriter.cs`.
