# ADR-0004: M1 same-origin cookie authentication

- **Status:** Accepted
- **Date:** 2026-10-22

## Decision
ASP.NET Core Identity stores users, password hashes and roles in PostgreSQL. The API issues an HTTP-only, SameSite=Lax session cookie. During development, the browser talks to Vite on `127.0.0.1:5173`; Vite proxies `/api` to the API on `127.0.0.1:5068`. The browser therefore sees same-origin requests and the API does not enable CORS. Production must place UI and API behind one HTTPS origin. Secure cookies are mandatory outside Development.

Every mutating M1 endpoint checks an ASP.NET antiforgery token from `GET /api/auth/csrf` sent in `X-CSRF-TOKEN`. The token is returned in JSON; the HTTP-only antiforgery cookie is maintained by the browser and requires HTTPS outside Development. The frontend fetches a fresh token before each mutation. Authentication failures use problem responses; five failed logins lock an account for 15 minutes.

## Bootstrap and operations
On development startup, EF migrations run and Admin/Viewer roles are ensured. An initial Admin is created only if `Bootstrap:Enabled=true`, the database has no users, and email/password are supplied through environment variables. User creation and Admin role assignment share a database transaction. The password must meet the Identity policy and is never stored in the repository. Disable bootstrap after the first run. Outside Development, apply migrations explicitly before starting the API; startup does not migrate the schema or create a bootstrap user.

## Consequences
The M1 UI has no user management flow. Additional users and roles require a later milestone or a controlled administrative setup. Cookie based production deployment needs same-origin HTTPS and shared ASP.NET Data Protection keys if the API is scaled to multiple instances.
