# Browser authentication

Customer and Admin have separate ASP.NET Core cookie schemes and names. The host checks the matching browser origin, validates a fresh antiforgery header on mutations including login and logout, and requires explicit endpoint authorization metadata. Cookie ports are not security boundaries. Cookies are HttpOnly with an explicit same-site policy; local HTTP is permitted only in Development. Private responses are not shared-cacheable.

```mermaid
sequenceDiagram
  participant Browser
  participant Identity
  participant Customers
  participant Audit
  Browser->>Identity: Request challenge and prove possession
  Identity->>Customers: Provision once through owned port
  Identity->>Audit: Append registration and login events
  Identity-->>Browser: Issue session cookie after transaction commits
```

Server-side sessions have idle and absolute expiration and are checked with account restrictions and current permissions. Logout and suspension revoke sessions. Password change rotates the admin session. The private key volume persists across API restarts; production requires externally managed key protection and HTTPS. Development auth routes are not registered in production, and no production customer or admin provider is configured in this phase.
