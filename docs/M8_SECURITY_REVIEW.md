# M8 security review (2026-10-23)

This is an application review, not a penetration test. The checks below use the current code, dependency advisories and real PostgreSQL integration tests. It does not certify the service for internet exposure.

| Priority | Finding | Action and evidence |
| --- | --- | --- |
| High | Product edits and BOM release lacked durable actor events. | Added module-owned append-only audit tables. Product create/update and BOM release save their audit row in the same EF transaction; PostgreSQL rejects audit UPDATE/DELETE. Catalog/BOM integration tests verify actor, source and trigger. |
| Medium | Login had account lockout but no per-client request limit. | Added 20 login attempts per minute per remote IP and a 429 integration assertion. A reverse proxy must pass a trusted client IP at the ingress if IP partitioning is desired there; the app intentionally does not trust arbitrary forwarded IPs. |
| Medium | Production transport protection relied entirely on deployment instructions. | Production now enables HSTS and HTTPS redirect to port 443; the production integration test verifies redirect, Secure/HttpOnly/SameSite cookies, and OpenAPI absence. Only configured Hosting:TrustedProxyIp is trusted for forwarded protocol. |
| Medium | Missing product/BOM audit and no request/query timing measurements. | Added correlation IDs, structured route/status/duration logs, request/error/conflict counters, PostgreSQL command-duration/error meters, MRP phase meters and readiness counter. Integration tests observe request and database measurements. |
| Low | Verbose EF command logs in development could reveal static SQL structure. | Command success logs are filtered below Warning. The interceptor records duration and operation type, never SQL text, parameters or connection strings. Unhandled errors log only the exception type and return a generic Problem Details response. |

## Existing controls checked

- Cookie authentication requires Admin for writes and allows Viewer reads. Each mutating module route uses a CSRF endpoint filter; auth login/logout validate the same antiforgery header. Real integration tests cover unauthorized requests, Viewer denials and missing CSRF.
- Identity has a 12-character password minimum, digit and symbol requirements, unique email and 5-failure lockout. Session cookies are HttpOnly and SameSite=Lax; Secure is required outside Development.
- Inputs are validated in services and database constraints; user sort fields in Reporting are whitelisted. EF LINQ and interpolated SQL parameterize values. No dynamic user-provided SQL identifier is accepted.
- The application has no cross-origin API access policy because the UI and API are served from one origin. The production deployment must use one HTTPS origin. Health and readiness expose only status; OpenAPI is Development-only.
- NuGet transitive vulnerability query returned zero listed advisories for all 13 projects. npm audit of the lockfile returned zero reported vulnerabilities across 301 dependencies on 2026-10-23. Advisory databases change, so CI repeats both checks.

## Remaining risk

The request rate limit partitions by socket remote IP. In a proxy deployment, the ingress must enforce its own abuse controls or pass verified client identity; no arbitrary X-Forwarded-For value is trusted. Audit rows cannot be modified through ordinary SQL under the app role, but a database owner/superuser can disable triggers. There is no third-party security test, DAST run, multi-user access matrix or secret rotation procedure in this milestone.
