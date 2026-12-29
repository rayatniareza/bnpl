# CRM capability and source-contract map

Source observations are for the [Pre-CRM Baseline](../../reports/RY-CRM-001-report.md). The [module catalog](../../architecture/module-catalog.md), [application inventory](../../audits/RY-BNPL-AUDIT-001/02-APPLICATION-INVENTORY.md) and [API inventory](../../audits/RY-BNPL-AUDIT-001/12-API-INVENTORY.md) establish the existing context. No CRM/ticket endpoint or module was found. Existing administrative HTTP and private services are evidence of owner functionality, not safe cross-module integration points. Proposed reads are additive; names below describe purpose rather than committed interface names.

In this table, source paths are relative to `backend/src/Modules/<Module>/RY.<Module>/`.

| Owner | Existing implementation evidence | CRM reuse and additive gap |
|---|---|---|
| Identity | `Domain/Permissions.cs`, `IdentityModule.cs`, `Infrastructure/Sessions.cs`, `Presentation/Endpoints.cs`; `Contracts/Customers.cs` publishes `ICustomerAccess`, `ICustomerProvisioner`. | Reuse current Admin/Customer scheme and permission evaluation, not session revocation/provisioning. Add catalog grants and narrow active eligible operator options/eligibility if directory reads are too broad. CRM manages operational assignment, not credentials. |
| Customers | `Contracts/ICustomerCreditLookup.cs`: `GetForIdentityAsync` and `GetForCustomerAsync`; `Presentation/CustomerEndpoints.cs` owns admin/profile, KYC reviews, documents and `/me`. | Reuse identity-to-customer lookup and eligible status. Add scoped `Lookup` and `Profile` projection including masked contacts and approved lifecycle fields; separate paged review history and document metadata/access approval. Existing credit profile alone lacks those fields. |
| Merchants | `Contracts/MerchantQueries.cs`: `IMerchantQueries.GetMerchantSummary`, operational/branch status; `Presentation/MerchantEndpoints.cs`. | Reuse minimal summary for validated Orders refs; no `IMerchantSales` quote, bank or payout destination in CRM. Add bounded batched summaries only if needed. |
| Organizations | `Contracts/IOrganizationQueries.cs`: `GetCustomerMemberships`, `GetOrganizationSummary`, applicable program configuration; `Presentation/OrganizationEndpoints.cs` owns membership/admin APIs. | Reuse membership and basic organization summaries through validated linkage; add a bounded safe customer program linkage/history query if current contract cannot represent all approved historical relationships. Do not copy ceilings or organization roster. |
| Credit | `Contracts/Capacity.cs` (`ICreditFacilityQuery`, `ICreditUtilizationQuery`, `FacilityView`, `ReservationView`, `MovementView`); `Presentation/CapacityEndpoints.cs`, `Presentation/CreditApplicationEndpoints.cs`, `Application/CreditApplicationQueries.cs`. | Reuse available customer-scoped facility reads only where contract/DTO fits. Add customer-scoped application list/detail and paged reservations/movements timeline returning authoritative amounts/flags, ref and source date. Never invoke reserve, capture, restore or adjustment. |
| Products | `Contracts/ProductCatalog.cs`: `IProductCatalogQuery` effective catalog/version lookup; `Presentation/ProductEndpoints.cs` includes development-only previews. | Reuse version label/terms for a verified facility or application, narrow return to approved fields. Missing historical label handling if effective catalog route excludes retired versions. Never substitute current version or illustrative amount. |
| Risk | `Contracts/RiskAssessment.cs`: assessment/preview services; `Presentation/RiskEndpoints.cs` admin assessments list/detail, simulation separately gated. | Add read-only customer + application keyed status projection with decision time and approved status only. Do not call assessment or preview as part of Customer 360, or leak reasoning/evidence. |
| Orders | `Contracts/Orders.cs`: `OrderView` etc.; `Presentation/OrderEndpoints.cs`: customer purchases and admin history/refund reads; `Infrastructure/OperatorOrders.cs` provides detail correlations. | Add published bounded customer purchase/cancellation/refund history and typed relation checks for order/refund IDs. Do not return checkout tokens, merchant economics or journals. Track refund stages independently; no refund command in CRM. |
| Lending | `Contracts/LoanBook.cs`: `ILoanBook.ListAsync` and `LoanSummary` with installments; `IDuePrincipalQuery` for owner controls; `Presentation/LoanEndpoints.cs` exposes loan/installment and repayment reads. | Reuse explicitly customer-filtered loan read after review, never broad list/aggregate or write. Add bounded scoped schedules, repayments and owner-calculated upcoming/outstanding/overdue summary with business date. Keep payment outcome and allocation separate. |
| Payments | `Contracts/Payments.cs`: `IPaymentOperations.FindAsync`, `RecentAsync` and `PaymentResult`; `Presentation/PaymentEndpoints.cs` admin reads/inquiries. | ID-only lookup and status-only list do not authorize customer access. Add customer + business-purpose scoped intent/list and redacted evidence tied to verified Orders/Lending/refund references; party ID alone cannot establish every purpose. Do not actively inquire, simulate, consume or resolve from CRM. |
| Settlement | `Contracts/Payables.cs`: merchant-scoped `IMerchantPayables`; `Presentation/PayableEndpoints.cs` admin order-payable, batches and merchant statements. | R2 only: add authorized order-linked payable/outcome projection for dispute, verifying customer/order/merchant linkage and operator grant. No merchant-wide balances, destination, payout or batch controls. |
| Collections | `Presentation/CollectionEndpoints.cs`, `Application/ICollectionDesk.cs`, `Infrastructure/CollectionDesk.cs`: admin list/history joins locally via Lending `IDuePrincipalQuery`; worker development gated. | Add published paged customer/loan-linked case status/counts; redact contact summaries if not separately authorized. No collection task execution from CRM. |
| Notifications | `Contracts/Notifications.cs`: `INotificationPublisher`, Customer/Merchant audience and current financial notice kinds; `Presentation/InboxEndpoints.cs`. | Reuse persisted inbox. Add support notice kinds, route targets and deduplication semantics or CRM delivery intent per [architecture](architecture.md); do not store conversation text in notices. |
| Audit | `Contracts/IAuditWriter.cs`; `Presentation/AuditEndpoints.cs` scoped admin permission and sensitive metadata handling. | Reuse writer for metadata; add subject-filtered allowlisted read projection with separate grant if current audit API is too broad. No general raw payload search from CRM. |

Every new owner read takes trusted caller scope and applicable subject/typed relationship, bounded filters and stable pages; returns minimal typed facts and freshness, with explicit missing/denied/unavailable semantics. No CRM writes or references to private owner types. Confirm contract + availability (including development gates) with each owner before approval of its slice. [Customer 360 field ownership](architecture.md#customer-360-composition) is the authoritative presentation matrix.

## Capability inventory and configurable taxonomy

| Group | Proposed capability and release |
|---|---|
| Customer 360 | R1 owner-backed customer, finance and support reads, authorized audit and notes; R2 interaction and dispute context. |
| Ticket management | R1 server reference, customer/agent create, classification, priority, assignment and virtual unassigned work, persisted conversation/notes/attachments/history, related links, resolution and reopening, filters/paging; R2 persisted queues. |
| Investigations, complaints, disputes | R2 typed restricted cases and evidence, formal registration, supervisor and referral/review. Configure case types for payment/missing repayment, purchase discrepancy/refund, credit/KYC complaint, merchant/organization dispute and account access. |
| Support operations | R1 assignment/dashboard; R2 teams, queue workload, SLA/clock/escalations and supervisor review; advanced metrics R3. |
| Communication | R1 ticket conversation and local notices; R2 manual call/SMS/email metadata and notes; R3 optional adapters and consent/contact preference controls. No audio platform. |
| Knowledge / analytics | R3 FAQ, internal/troubleshooting content, versioned templates, publish/archive, reproducible [metrics](release-scope.md#metric-definitions-r3-basic-count-subset-r1), surveys and separately approved AI. |

Proposed initial taxonomy seeds (examples of editable child categories, stable keys, Persian localization and active flags approved by Product); category never grants access or creates a formal case. See [settings](backoffice-ui.md).

| Root | Example subcategories |
|---|---|
| Registration and Login | OTP not received; access blocked |
| Account Management | Contact update; account status |
| Identity Verification | Document upload; review delay |
| Credit Application | Application status; decision inquiry |
| Credit Limit | Available limit; limit explanation |
| Credit Restriction | Facility restriction; merchant restriction |
| Purchase | Purchase not shown; cancellation |
| Payment | Failed payment; pending confirmation |
| Installments | Schedule question; overdue status |
| Repayment | Missing allocation; early repayment inquiry |
| Refund | Refund timing; refund not received |
| Merchant Complaint | Service concern; disputed purchase |
| Organization Credit | Membership link; program eligibility |
| Technical Issue | App error; accessibility |
| General Inquiry | Product information; other |
