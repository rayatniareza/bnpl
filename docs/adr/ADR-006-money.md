# ADR-006: Monetary Representation and Currency Units

**Status:** Accepted for RY-BNPL-001.

**Context:** Toman is the display unit, IRR the accounting currency. A Rial may be a tenth of a Toman and valid `long` amounts can exceed JavaScript integer precision.

**Decision:** Use immutable signed integer Rials with currency checks and checked arithmetic. Convert explicitly at ten Rials per Toman. Reject fractional Rials. Transfer integer strings with `currency: "IRR"`; parse with `BigInt` in browsers.

**Considered alternatives:** Whole Toman loses remainders. Binary floating point and JSON numbers can corrupt values silently in client code.

**Consequences:** Display fractional Toman exactly. Validate range at boundaries, and apply sign restrictions in the use case, not the shared value type.

**Implementation references:** `Money` in `RY.SharedKernel`, `frontend/packages/localization`, [precision examples](../architecture/financial-foundations.md#exact-amounts).
