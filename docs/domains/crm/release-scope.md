# Release scope and dependencies

| Release | Ship when functional, persisted and authorized | Do not pull forward | Complexity |
|---|---|---|---|
| R1 Foundation | Customer 360 owner reads, configurable categories, ticket lifecycle, simple assignment and worklists, public replies, internal notes, attachments, Customer App support, basic dashboard | No persisted queues/teams/SLA, formal cases, provider integration, advanced reporting or AI | High; Customer 360 contract breadth and trust boundary dominate |
| R2 Operational Excellence | Queues/teams, typed cases/complaints/disputes, governed evidence/referrals, SLA and escalation, manual interaction history | No transfers or financial execution from CRM; no external channel platform | Very high; custody, clock logic and owner coordination |
| R3 Advanced Support | KB/templates, governed analytics and surveys, adapter-based comms, optional AI support after review | No automatic AI send, decision or owner operation, no telephony/recording platform | High; consent, publishing and metrics |

```mermaid
flowchart LR
  S[Owner approval and contract decisions] --> A[002 Customer 360]
  S --> B[003 Ticket engine]
  A --> C[004 Backoffice]
  B --> C
  B --> D[005 Customer Support]
  C --> Q1[QA-001 Foundation]
  D --> Q1
  Q1 --> E[006 Cases and Complaints]
  Q1 --> G[008 Queues and Teams]
  E --> F[007 Disputes]
  G --> H[009 SLA]
  Q1 --> I[010 Interactions]
  E --> Q2[QA-002 Advanced slices]
  F --> Q2
  H --> Q2
  I --> Q2
  H --> J[011 Knowledge and Analytics]
  I --> J
  J --> Q2
  Q2 --> Q3[QA-003 Security and Regression]
```

002 and 003 can proceed in parallel only after explicit approval and applicable owner sign-off; 002's CRM tickets/notes tab depends on the later ticket query, not on model coupling. QA-002 can run R2 and then R3 suites on separately identified commits; QA-003 is the full release gate and never substitutes for the independent MVP verification. External provider integrations and AI need separate implementation authorization beyond 011, with data processing, retention and human-review decisions.

## Metric definitions (R3; basic count subset R1)

All dashboards use authorized scope at query time; no count leaks from inaccessible records. Report UTC event snapshots bucketed by Tehran business date, filtered by explicit half-open date interval `[start,end)` plus agreed dimensions. Freeze category/queue/agent attribution at the relevant milestone (creation for intake, agent at milestone for duration/work done). Point-in-time metrics reconstruct from history/projected state including historical assignment. Show period, denominator, freshness and definition version. Empty denominator is not zero percent. Report elapsed durations separately from business-clock durations; never mix them in a mean.

| Metric | Reproducible definition |
|---|---|
| Open / resolved | Open at instant = tickets in New/Open/InProgress/either waiting; resolved in period = distinct ticket IDs with a transition to Resolved in period; report total resolution cycles separately. Cancelled and already closed are not open. |
| Average first response | Mean elapsed time from ticket creation to first qualifying public agent message; cohort by first response timestamp in period; show unanswered backlog separately. No system notice or note qualifies. |
| Average resolution | Mean elapsed time from creation/reopen to Resolved per completed cycle with resolution in period; exclude cancelled cycles, disclose count. For SLA duration use policy clock with allowed pauses. |
| SLA compliance | For each milestone, eligible cycles whose due instant occurs in period, resolved/answered on or before due divided by all such due cycles (including unresolved breaches, excluding pre-due cancelled and no-policy cycles). Freeze due outcome history; suppress if no denominator. |
| Agent workload | Count active tickets assigned at snapshot instant by operator and priority; unassigned separately. Completed work uses action events, not current assignment. |
| Category distribution / reopened | Distinct tickets created in period by intake category; distinct tickets with Resolved→Open event in period and separate reopen event count. If rate needed, use first-resolved cohort followed for full approved reopen window and report share reopened within it. |
| Complaint frequency | Count formal case registrations per period/type, not merchant ticket classifications or repeat messages; display withdrawn/cancelled separately without erasing intake. |
| CSAT | Valid responses submitted in period, mean score and distribution on the approved scale; separately show response rate for matured invitation cohort (`responded / eligible invitations delivered`), with sample-size thresholds. |
