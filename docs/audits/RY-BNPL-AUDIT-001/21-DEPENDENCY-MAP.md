# 21 — Dependency map

## Boundary model

RY is a single-operator modular monolith. The catalog says a module owns its model, invariants, configuration, use cases, persistence, migrations, tests and published interfaces. Cross-module references must be through published contracts only; no cycles, shared EF entities, cross-schema reads/writes or private types. The host composes modules. This document records **project-reference edges found in module `.csproj` files** plus the expected catalog boundary; it does not independently prove every runtime call adheres to that boundary.

## Module-to-module project-reference edges

Arrow means “project references / compiles against.” Shared Kernel and building blocks are omitted from this graph; they are not module-to-module edges.

```text
Identity       -> Audit
Customers      -> Identity, Audit
Merchants      -> Identity, Audit
Organizations  -> Customers, Audit
Products       -> Risk, Audit
Credit         -> Customers, Merchants, Organizations, Products, Risk, Audit
Payments       -> Credit, Ledger, Audit
Orders         -> Merchants, Customers, Credit, Products, Payments, Lending,
                  Settlement, Treasury, Ledger, Notifications, Audit
Lending        -> Products, Customers, Credit, Payments, Ledger, Audit, Notifications
Settlement     -> Merchants, Payments, Ledger, Audit, Notifications
Treasury       -> Payments, Ledger, Audit
Reconciliation -> Payments, Lending, Credit, Settlement, Treasury, Ledger, Audit
Collections    -> Lending, Notifications, Audit
Notifications  -> Customers, Merchants
Ledger         -> Audit
Audit          -> (no module project references)
```

Evidence is the `ProjectReference` element in each corresponding file under `backend/src/Modules/<Module>/RY.<Module>/RY.<Module>.csproj`. The Host references module projects by wildcard in `backend/src/Host/RY.Api/RY.Api.csproj`, then registers modules in `backend/src/Host/RY.Api/ModuleRegistry.cs`.

## Catalog-allowed contracts vs observed references

The catalog's allowed edges broadly correspond to the listed references: Identity→Notifications is allowed in the catalog but no direct project reference was found; several other catalog allowances are contracts that do not necessarily require a project edge in a particular implementation. Orders, Payments, Lending, Settlement, Treasury, Reconciliation and Collections are explicitly described as development-only slices in the catalog. The catalog also states that an event consumer depends on the publisher's event contract, and Orders can consume Payments evidence without Payments importing Orders.

Project references only establish compile-time assembly availability. They do not prove that called types are in a public `Contracts` namespace. The architecture test is intended to check this at type-reference level. This discovery did not run that test.

## Boundary checks present in source

`backend/tests/RY.ArchitectureTests/Boundaries.cs` defines checks for:

1. Domain/application not depending on infrastructure, presentation, web, EF, Npgsql, Host, or other module assemblies; contracts not depending on adapters/domain/application; exported module types constrained to contracts/module entry points.
2. Cross-module project-reference allowlists and referenced module types restricted to `<Assembly>.Contracts.*` namespaces.
3. Credit/Products/Risk and Ledger accounting separation (no Ledger dependency from Credit/Products/Risk and no Product/Risk/Credit dependency from Ledger).
4. Kernel independence and graph acyclicity; no web/persistence dependencies in endpoint namespaces; Identity not owning customer profile/KYC types.
5. Template/shared-UI restrictions unrelated to database sharing.

These are test definitions, not pass results. No test/build was run. Not every rule is a database integration test, and static assembly checks cannot alone prove authorization, data isolation, transaction correctness, migration safety, or production operational behavior.

## Review considerations

- **Dense workflow dependency fan-in:** Orders has the broadest listed reference set (11 module dependencies); Lending and Reconciliation also span multiple modules. Review that all cross-module calls use published contracts, opaque IDs/minimal data, and do not reach private types or other schemas.
- **No reverse Orders edge from Payments:** This matches the catalog's event-contract direction principle; keep provider/payment persistence independent from direct order-state mutation.
- **Ledger boundary:** Ledger is the designated owner of journals and balances. Financial consumers use published Ledger contracts; no direct SQL/shared entities. `docs/architecture/financial-posting.md` documents synthetic development integrations and cautions that accounting mappings are not production treatment approval.
- **Development-only behavior:** Catalog statuses for 006–008 workflows explicitly do not imply real-provider integration or readiness. A compiled project reference or route is not evidence of production capability.
- **Host composition is not isolation:** The host references all module projects and handles composition; module schema ownership and contract-only communication remain module-level requirements.

## Evidence paths

- `docs/architecture/module-catalog.md`
- `docs/architecture/financial-posting.md`
- `backend/src/Host/RY.Api/RY.Api.csproj`
- `backend/src/Host/RY.Api/ModuleRegistry.cs`
- `backend/src/Modules/<Module>/RY.<Module>/RY.<Module>.csproj`
- `backend/tests/RY.ArchitectureTests/Boundaries.cs`

## Verification statement

The map is a source-level discovery based on the dirty worktree, not a verified clean-commit dependency graph. Auth/OTP-related edits were uncommitted at inspection time. Architecture checks, unit tests, integration tests, builds, and database checks were not run for this document set; no test pass or production-readiness conclusion is implied.
