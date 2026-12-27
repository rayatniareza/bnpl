# Module catalog

RY is one operator with multiple business counterparties. A module owns its model, invariants, configuration, use cases, persistence, migrations, tests and published interfaces. Its schema is not an API. The registry describes boundaries, not live business capabilities.

The diagnostic registry retains **Foundation** for registered infrastructure. Identity, Customers and Audit now also have development workflows. **Planned** reserves a name and schema only. Task numbers reference the [roadmap](../tasks/roadmap.md).

The allowed column lists proposed direct references to other modules' **public contracts only**. All unlisted references, cycles, private types, shared EF entities, foreign schema reads and writes are forbidden. The prohibited column highlights a likely mistake for each owner. All domains may use the minimal Shared Kernel. Revisit this table and boundary tests before adding an edge.

| Module / schema | Responsibility and owned concepts | Expected public contract | Allowed | Prohibited example | Task / status |
| --- | --- | --- | --- | --- | --- |
| Identity / `identity` | Authenticate principals; credentials, sessions, roles, permissions | ICustomerAccess, ICustomerProvisioner port | Notifications, Audit | Customer profile edits | 002 Development |
| Customers / `customers` | Manage consumer lifecycle, documents, KYC | Implements provisioning port | Identity, Audit | Managing credentials | 002 Development |
| Merchants / `merchants` | Onboard merchants; agreements, branches, terminals | IMerchantQueries | Identity, Audit | Setting payable balances | 003 Development |
| Organizations / `organizations` | Manage corporate accounts, agreements and employment links | IOrganizationQueries | Identity, Customers, Audit | Granting credit | 003 Development |
| Products / `products` | Version BNPL product definitions, eligibility parameters and terms | IProductCatalogQuery, IProductEligibilityService | Risk, Audit | Editing active loans | 005 Development |
| Credit / `credit` | Manage applications, limits, reservations and utilization | ICreditReservationService, ICreditCaptureService, ICreditRestorationService | Customers, Organizations, Merchants, Products, Risk, Audit | Writing accounting entries or reading order tables | 005 Development |
| Risk / `risk` | Assess applicants; policies and immutable recommendation evidence | IRiskAssessmentService | Audit | Mutating limits | 005 Development |
| Orders / `orders` | Coordinate purchases, checkout sessions, cancellations, refund corrections and late-receipt recovery | HTTP Invoice, CheckoutView, OrderView and RefundView contracts | Merchants, Customers, Credit, Payments, Products, Lending, Settlement, Treasury, Ledger, Notifications, Audit | Handling provider secrets | 006 Development only |
| Payments / `payments` | Persist payment intents, append-only provider attempts/evidence, consumption, synthetic PSP deposits and authorized unknown-outcome decisions | IPaymentOperations, ICreditPaymentVerification, IPaymentReconciliation, IManualPaymentResolution | Ledger, Audit | Updating order state directly | 006 Development only |
| Lending / `lending` | Service contracts, schedules, installments, repayment evidence and allocations | IInstallmentSchedule, ILoanBook, IDuePrincipalQuery | Orders, Credit, Payments, Ledger, Notifications, Audit | Amending journal lines | 007 Development only |
| Ledger / `ledger` | Own accounts, parties, journals, projections and periods | IFinancialPostingService, IJournalReversalService, IFinancialBalanceQueryService | Audit | Applying lending policy or processing payments | 004 Development |
| Settlement / `settlement` | Calculate merchant payables, claim payable items, and execute maker-checker payout batches | IMerchantPayables | Merchants, Orders, Payments, Treasury, Ledger, Audit | Editing funding sources | 008 Development only |
| Treasury / `treasury` | Manage internal capital, partner funding commitments, verified receipts/repayments and purchase allocation | IPurchaseFunding, IFundingControlQuery | Ledger, Audit | Building merchant batches | 008 Development only |
| Reconciliation / `reconciliation` | Import bounded CSV/XLSX statements, match provider evidence, expose six aggregate controls, Credit movement integrity and organization/program position totals, and track discrepancy cases | Development-only administrative HTTP API; consumes IPaymentReconciliation and ICreditReconciliationQuery | Ledger, Payments, Credit, Lending, Settlement, Treasury, Audit | Rewriting source records or balancing discrepancies | 008 Development only |
| Collections / `collections` | Detect overdue installments, maintain collection cases, contacts and follow-up commitments | Development-only administrative HTTP API; consumes IDuePrincipalQuery | Lending, Notifications, Audit | Changing due dates or credit facilities directly | 007 Development only |
| Notifications / `notifications` | Persist transactional local notices, delivery attempts and read state | INotificationPublisher | Audit | Issuing or validating OTPs or calling external messaging services | 002 Development; extended 006-008 |
| Reporting / `reporting` | Build read models, reports and analytics | GetReport | Published read/event contracts of all other modules | Live joins across schemas | 009 Planned |
| Audit / `audit` | Record security and operational actions; actor, subject and outcome | IAuditWriter | None | Calling back into audited workflows | 002 Development |

An event consumer references the publisher's event contract, not vice versa. For example, Orders can consume Payments evidence without Payments importing Orders. Pass opaque IDs and the minimum necessary data. A caller must still check access to the referenced resource. The 006-008 development slices use local synthetic provider behavior only; these statuses do not imply production readiness or real-provider integration.
