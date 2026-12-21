# RY engineering contract

RY BNPL is one Iranian operator serving individuals, organizations and merchants. No generic tenancy, white labels or independent deployments per organization. Enforce explicit resource relationships server-side. Inspect status, local instructions, relevant code, tests, docs and running services before editing. Preserve existing behavior and user changes. No unrelated refactors, unrequested commits, destructive resets or invented success states.

## Boundaries

Use the .NET 10 modular monolith, ASP.NET Core DI, FluentValidation, EF Core/Npgsql, Serilog and OpenTelemetry. Read `docs/architecture/module-catalog.md` and `docs/adr/`. Host composes modules. Presentation translates HTTP to application slices; application depends on domain and ports, infrastructure implements ports. Keep implementation internal, domain free of web and persistence. Use only published contracts across modules; no cycles, shared entities, cross-schema reads/writes or global business context. Each module owns mappings, schema, migrations, tests and history. Add only immediately useful invariant primitives to the kernel. Avoid generic repositories, new frameworks, brokers or services without reviewed need.

Store signed checked integer IRR, never floating point. Wire `amountRial` as a decimal string with `currency: IRR`; parse as BigInt. Preserve tenths of Toman. Document transaction isolation, concurrency, retries, deduplication, reversal and recovery for every financial change. Preserve audit trails and balanced immutable postings. In-memory dispatch cannot guarantee delivery. Use TimeProvider, UTC instants, business dates in Asia/Tehran and Jalali display.

Use strict TypeScript, React/Vite, pnpm workspaces, Tailwind and shared UI/tokens, React Router, Query for remote state, local state by default, Zustand only for shared client state, RHF/Zod for forms. Import public exports, not app internals. Natural fa-IR RTL copy, isolated Latin IDs, keyboard focus and mobile layouts are required. No fabricated balances, authentication or successful checkout. Never cache private responses or blindly retry mutations.

## Delivery

Keep secrets out of Git, logs, images and Vite. Validate inputs and config; enforce exact CORS, HTTPS outside development, sanitized Problem Details and protected diagnostics. Never disable TLS verification. Review migration SQL and run only against the intended database. Preserve `./scripts/setup.sh`, `./scripts/dev.sh`, `./scripts/migrate.sh`, `./scripts/test.sh`, `./scripts/stop.sh`. Build with `dotnet build backend/RY.slnx` and `pnpm build`. Add real boundary and behavior tests, including PostgreSQL and browser tests where relevant. Run checks and report exact evidence, failures and skipped checks; do not weaken tests. Update docs, ADRs, lockfiles and `docs/reports/<task>-report.md` for changed behavior.

Follow `docs/tasks/roadmap.md`. Only implement the explicitly authorized phase. Wait for owner review before 006.

Only Ledger owns journals and balances. Use its published contracts, never SQL or shared entities. Include stable event and retry identifiers. Do not treat a posting as committed before the outer transaction completes. Never bypass maker-checker separation or edit posted facts. Read `docs/architecture/financial-posting.md` before integrating a financial workflow.

Use the neutral `scripts/module-template` and run `bash scripts/test-generator.sh` after generator changes. Private browser APIs must declare explicit authorization metadata and match the appropriate Customer, Merchant, or Admin origin and scheme. Authenticate the principal first, then resolve current merchant and branch membership server-side on every scoped operation; never treat a selected merchant ID as a grant. Keep module calls sequential within the local transaction, including audit writes. Never put secrets in command arguments or browser artifacts. Only synthetic data may enter development OTP and KYC flows. Development approval is not external verification or credit eligibility.
