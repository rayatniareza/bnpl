# Module catalog

RY is one operator with multiple business counterparties. A module owns its model, invariants, configuration, use cases, persistence, migrations, tests and published interfaces. Its schema is not an API. The registry describes boundaries, not live business capabilities.

The diagnostic registry retains **Foundation** for registered infrastructure. Identity, Customers and Audit now also have development workflows. **Planned** reserves a name and schema only. Task numbers reference the [roadmap](../tasks/roadmap.md).

The allowed column lists proposed direct references to other modules' **public contracts only**. All unlisted references, cycles, private types, shared EF entities, foreign schema reads and writes are forbidden. The prohibited column highlights a likely mistake for each owner. All domains may use the minimal Shared Kernel. Revisit this table and boundary tests before adding an edge.

| Module / schema | Responsibility and owned concepts | Expected public contract | Allowed | Prohibited example | Task / status |
| --- | --- | --- | --- | --- | --- |
| Identity / `identity` | Authenticate principals; credentials, sessions, roles, permissions | ICustomerAccess, ICustomerProvisioner port | Notifications, Audit | Customer profile edits | 002 Development |
| Customers / `customers` | Manage consumer lifecycle, documents, KYC | Implements provisioning port | Identity, Audit | Managing credentials | 002 Development |
| Merchants / `merchants` | Onboard merchants; agreements, branches, terminals | ResolveTerminal | Identity, Audit | Setting payable balances | 003 Planned |
| Organizations / `organizations` | Manage corporate accounts, agreements and employment links | CheckEmployment | Identity, Customers, Audit | Granting credit | 003 Planned |
| Products / `products` | Version BNPL product definitions, eligibility parameters and terms | GetProductTerms | Audit | Editing active loans | 005 Planned |
| Credit / `credit` | Manage applications, limits, reservations and utilization | ReserveCredit, CaptureReservation, ReleaseReservation | Customers, Organizations, Products, Risk, Audit | Reading order tables | 005 Planned |
| Risk / `risk` | Assess applicants; policies, evidence and decisions | AssessRisk | Customers, Products, Audit | Mutating limits | 005 Planned |
| Orders / `orders` | Coordinate purchases, checkout sessions, cancellations and returns | GetCheckout, CancelOrder | Merchants, Customers, Credit, Payments, Products, Audit | Handling provider secrets | 006 Planned |
| Payments / `payments` | Execute provider transactions, verify callbacks and manage refunds | StartPayment, PaymentConfirmed | Ledger, Audit | Updating order state directly | 006 Planned |
| Lending / `lending` | Service contracts, schedules, installments and repayment allocations | GetSchedule, InstallmentOverdue | Orders, Credit, Products, Payments, Ledger, Audit | Amending journal lines | 007 Planned |
| Ledger / `ledger` | Account for value; accounts, journals, postings and reversals | PostJournal, ReverseJournal | Audit | Applying lending policy | 004 Planned |
| Settlement / `settlement` | Calculate merchant payables and execute payout batches | GetPayable, SettlementCompleted | Merchants, Orders, Payments, Treasury, Ledger, Audit | Editing funding sources | 008 Planned |
| Treasury / `treasury` | Manage internal capital, partner funding and liquidity | GetLiquidity, AllocateFunding | Ledger, Audit | Building merchant batches | 008 Planned |
| Reconciliation / `reconciliation` | Match statements to transactions; exceptions and investigations | OpenDiscrepancy | Ledger, Payments, Settlement, Treasury, Audit | Rewriting source records | 008 Planned |
| Collections / `collections` | Manage delinquency cases and recovery actions | OpenCase, RecordContact | Lending, Customers, Notifications, Audit | Changing due dates directly | 007 Planned |
| Notifications / `notifications` | Deliver communications; templates, channels and delivery attempts | RequestDelivery | Audit | Issuing or validating OTPs | 002 Planned |
| Reporting / `reporting` | Build read models, reports and analytics | GetReport | Published read/event contracts of all other modules | Live joins across schemas | 009 Planned |
| Audit / `audit` | Record security and operational actions; actor, subject and outcome | IAuditWriter | None | Calling back into audited workflows | 002 Development |

An event consumer references the publisher's event contract, not vice versa. For example, Orders can react to PaymentConfirmed without Payments importing Orders. Pass opaque IDs and the minimum necessary data. A caller must still check access to the referenced resource.
