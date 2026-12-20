# ADR-007: Time, Time Zones and Jalali Calendar

**Status:** Accepted for RY-BNPL-001.

**Context:** An event near midnight UTC may belong to a different Tehran business day. A due date is not a point in time.

**Decision:** Obtain instants from `TimeProvider`, use UTC `DateTimeOffset`, store `timestamptz` and transmit ISO 8601 UTC. Resolve `Asia/Tehran` before deriving a business date. Keep date-only values as Gregorian `DateOnly` / `date` and `YYYY-MM-DD` on the wire. Display dates using the Persian calendar, month names and digits.

**Considered alternatives:** Server-local time depends on deployment. A fixed offset ignores historical zone rules. Persisting formatted Jalali strings complicates ordering and interchange.

**Consequences:** Test midnight and year transitions with controlled clocks. Never shift a date-only value as if it were a UTC instant. Scheduling and holiday rules belong to Lending in 007.

**Implementation references:** `backend/src/Host/RY.Api` system time, `frontend/packages/localization`, `/api/v1/system/info`.
