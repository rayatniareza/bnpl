# Development credit lifecycle

The customer accepts the identified product version, then submits for deterministic assessment and operator review. Preserve the accepted terms and timestamp along with decision history. A recommendation cannot activate a facility. Approval rechecks current eligibility and applicable ceilings; activation is a separate effect linked to one approved application. Rejection, correction requests and withdrawal must not create spendable capacity.

Each facility has its own exact limit, outstanding exposure, reservations, blocks and draw capacity. Suspension or freeze makes spending unavailable without erasing any of those figures. Repayment can reduce utilized principal on a non-operational facility without making it eligible to spend. A corporate restriction does not implicitly modify a customer's personal facility.

Product and risk management are opt-in permissions. A ProductManager or RiskManager prepares versions; a CreditApprover approves them. A CreditOfficer prepares facility adjustments; a distinct CreditApprover authorizes a proposed material limit change. Customer ownership and operator grants are verified by the server, not inferred from a selected browser route. Temporary development credentials are set from Backoffice user management after running `./scripts/create-dev-admin.sh` when role provisioning is needed.

These agreements and approvals are synthetic. Do not model ordinary cash, debt, income, or payable accounting events from their creation, and do not treat development KYC as production verification.

## Customer quote and consent

The quote is a read, not a reservation. The maximum is constrained by current product terms, customer and organization capacity, and the effective risk policy. Identifiers in the route select an offer; they do not establish eligibility. The application-specific offer read verifies ownership and excludes the application itself from the duplicate check. Money remains an integer Rial string on the wire.

The Customer App saves a draft before requesting explicit consent. Changes to a draft or its quote require review, not a silent amount substitution. Write operations use the existing read-committed host transaction, scope locks, application version and duplicate controls. On a conflict, refetch the application and offer before acting again. Do not blindly retry a write with an uncertain result. Quote, draft and submission do not change balances, so there is no ledger reversal associated with these steps; later approval and activation retain their existing independent checks.
