# Development credit lifecycle

The customer accepts the identified product version, then submits for deterministic assessment and operator review. Preserve the accepted terms and timestamp along with decision history. A recommendation cannot activate a facility. Approval rechecks current eligibility and applicable ceilings; activation is a separate effect linked to one approved application. Rejection, correction requests and withdrawal must not create spendable capacity.

Each facility has its own exact limit, outstanding exposure, reservations, blocks and draw capacity. Suspension or freeze makes spending unavailable without erasing any of those figures. Repayment can reduce utilized principal on a non-operational facility without making it eligible to spend. A corporate restriction does not implicitly modify a customer's personal facility.

Product and risk management are opt-in permissions. A ProductManager or RiskManager prepares versions; a CreditApprover approves them. A CreditOfficer prepares facility adjustments; a distinct CreditApprover authorizes a proposed material limit change. Customer ownership and operator grants are verified by the server, not inferred from a selected browser route. Temporary development credentials are set from Backoffice user management after running `./scripts/create-dev-admin.sh` when role provisioning is needed.

These agreements and approvals are synthetic. Do not model ordinary cash, debt, income, or payable accounting events from their creation, and do not treat development KYC as production verification.
