# Security

Report vulnerabilities privately to the repository owner via private security advisory or an established private channel. Include affected revision, impact and minimal sanitized reproduction. Never submit live tokens, national IDs, card data or logs with secrets. Rotate exposed credentials immediately and preserve restricted audit evidence.

Development containers are not a production distribution. Keep loopback bindings, random local credentials and diagnostics local. Use HTTPS at the application boundary, explicit HTTPS origins, least-privilege application roles, external secret injection and reviewed migrations in future deployments. Do not trust forwarded headers without configuring trusted proxies. No authentication exists yet. See [ADR-010](docs/adr/ADR-010-security.md) before introducing browser sessions.
