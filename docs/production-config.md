# Production configuration

Every setting a production NeedleBase site needs, and how the Api checks them at start-up.

Every setting a real NeedleBase deployment (MonsterASP.NET + helmutcode.com) needs. Nothing secret goes in the
repo: `appsettings.json` ships empty values, Development uses user-secrets, production uses **environment
variables** on the server.

Environment variable names use `__` (two underscores) for `:`. Example: `JwtSettings:SecurityKey` →
`JwtSettings__SecurityKey`.

## Start-up check

Outside Development (and the `Testing` environment used by integration tests) the Api validates its settings
**before it starts** (`src/NeedleBase.Api/Configuration/ProductionConfigValidator.cs`). If anything critical is
missing or wrong it stops with one message listing every problem (setting names only, never values). Optional
features that are simply off (email, WhatsApp, token issuer) are logged as warnings at start-up.

In the single-site layout ([deployment.md](deployment.md#one-site-one-app)) `Api:BaseUrl` is the **site root**
(`https://your-host/`): the Web's calls are relative `api/...` paths. The Web refuses to start without an https `Api:BaseUrl` outside Development, and with a bad
`ForwardedHeaders:*` or relative `DataProtection:KeysPath`.

On the server the Web hosts the Api in its own process (`Api:InProcess`, default `true` in the Web's
`appsettings.json`; `false` in Development, where the Api runs on its own). Both read the **same** settings: the
Web's `appsettings.json` (which carries the Api's defaults too) plus the site's `web.config` environment variables.
So every setting below, Api and Web, goes into the one site.

## Api (`src/NeedleBase.Api`)

| Setting (env var) | Required | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | yes | `Production` (IIS default when unset). Never `Development` on the server: Development migrates, seeds demo data and shows error details. |
| `ConnectionStrings__DefaultConnection` | **yes**, automatic | PostgreSQL. The release writes it from the `PROD_DB_MIGRATION_CONNECTION_STRING` secret (URI or Npgsql form, converted to `Host=..;Port=..;Database=..;Username=..;Password=..;SSL Mode=..`). Checked at start-up (an invalid string stops the Api). |
| `Database__MaxPoolSize` | no | Default 20. Connection-pool cap used when the connection string has no `Maximum Pool Size` (Npgsql's own default is 100). Keep it below the database's **Connection limit** (MonsterASP: database Overview page). |
| `JwtSettings__SecurityKey` | **yes**, automatic | ≥ 32 characters. The release writes the `JWT_SECURITY_KEY` secret, or a key derived from the database secret when that is unset. Changing it signs everyone out. |
| `JwtSettings__Issuer` / `JwtSettings__Audience` | no | Defaults `NeedleBaseApi` / `NeedleBaseClient`. |
| `JwtSettings__AccessTokenExpirationMinutes` / `RefreshTokenExpirationDays` | no | Defaults 60 / 7. |
| `FrontendBaseUrl` | **yes**, automatic | https address of the Web app (links in emails). The release writes it from `SITE_URL` into the site's `web.config`; set it yourself only for a manual deploy. |
| `GitHub__Owner` / `GitHub__Repository` | no | Defaults `Helmut-Essien` / `NeedleBase` (appsettings.json): where `GET /api/mobile/update` reads the Android `update.json`, and where the public `/download` page looks up the latest Stable and Beta APKs. |
| `GitHub__Token` | no | Only for a private repository or if the 60-calls-an-hour anonymous GitHub limit is ever hit (the Api caches update answers for 5 minutes; `/download` caches for 12 minutes and keeps a last-good answer for up to an hour). A read-only fine-grained token (Contents: read). Set it on the panel; never commit it. |
| `Platform__BaseUrl` | **yes**\* | https Platform licensing address (release: `PLATFORM_BASE_URL` variable). |
| `Platform__IntegrationKey` | **yes**\* | Secret from Platform for the `NB` product (release: `PLATFORM_INTEGRATION_KEY` secret; without both, the release writes `Platform__RequireLicenseKey=false`). |
| `Platform__TokenIssuer` | recommended | Expected licence-token issuer; empty = not checked (warning). |
| `Platform__RequireLicenseKey` | no | `true`/`false` (anything else is a start-up error). Default `true`. `false` = shops register without a key and are never locked (warning). \*Platform settings are only required while this is `true`. |
| `Platform__ServiceCode` | no | Product **Code** in Platform (default `NB`). Release writes `NB` when licensing is on, or `PLATFORM_SERVICE_CODE` if that variable is set. |
| `Platform__LockGraceDays`, `TimeoutSeconds`, `RecheckPollMinutes` | no | See [platform-licensing.md](platform-licensing.md). |
| `Email__Host`, `Email__Port`, `Email__Username`, `Email__Password` | optional, all or none | SMTP. Off when none set (invite/reset codes are shared by hand, Forgot password hidden). Half-set = start-up error. Gmail caps ~500 mails/day; use a real provider for launch. |
| `Email__FromAddress`, `Email__FromName`, `Email__AppBaseUrl` | no | From defaults to the username; links default to `FrontendBaseUrl`. |
| `WhatsApp__AccessToken`, `WhatsApp__PhoneNumberId` | optional, both or neither | Meta Cloud API. With them, at least one `WhatsApp__Templates__<Status>` is required. |
| `WhatsApp__AppSecret`, `WhatsApp__VerifyToken` | with WhatsApp | Webhook (delivery ticks, STOP). Missing = warning. See [whatsapp-setup.md](whatsapp-setup.md). |
| `WhatsApp__BusinessAccountId`, `ApiVersion`, `TemplateLanguage`, `DelaySeconds`, `MaxPerBusinessPerHour` | no | Defaults in `WhatsAppOptions`. |
| `ForwardedHeaders__KnownProxies` | if behind a proxy | Comma-separated proxy IPs (full form: `10.0.0.5`, not `10.5`, no ports) whose `X-Forwarded-For/-Proto` are trusted (loopback always is). Ask MonsterASP. Without it, every user looks like the proxy IP to the rate limits and login throttle. If the Api log says "The Web front end reaches the Api from X", add X here (the Web's calls re-enter through the host's network). |
| `ForwardedHeaders__KnownNetworks` | if behind a proxy | Comma-separated CIDR ranges, e.g. `10.0.0.0/8`. `/0` (trust everyone) is refused: anyone could fake their IP and dodge rate limits. |
| `DataProtection__KeysPath` | recommended | Absolute folder for the Api key ring (encrypts stored licence keys). Default `<site>/App_Data/Keys/Api`. When the Api runs inside the Web, a set `DataProtection__KeysPath` is the Web's folder and the Api uses its `Api` subfolder. |
| `RateLimits__AuthPermitPerMinute` / `RegisterPermitPer10Minutes` / `RefreshPermitPerMinute` | no | Defaults 30 / 10 / 300 per IP. |

## Web (`src/NeedleBase.Web`)

| Setting (env var) | Required | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | yes | `Production`. |
| `Api__BaseUrl` | **yes**, automatic | The **site root** (the Web calls `api/...` under it). The release writes it from `SITE_URL` into the site's `web.config`; set it yourself only for a manual deploy. |
| `Api__InProcess` | no | Default `true` (Production): the Web serves the Api under `/api` in the same process. `false` only if the Api runs as its own app at `Api__BaseUrl`. |
| `ForwardedHeaders__KnownProxies` / `KnownNetworks` | if behind a proxy | Same format as the Api. Needed so HTTPS redirect / Secure cookies see the real scheme. |
| `DataProtection__KeysPath` | recommended | Absolute folder for the cookie/antiforgery key ring. Default `<site>/App_Data/Keys`. |

## Data Protection keys: persist and back up

Both apps keep an encryption key ring on disk:

- **Api** (`App_Data/Keys/Api` or `DataProtection__KeysPath`): encrypts each shop's licence key. If lost, stored
  keys can't be read and those shops show "needs re-attach" until the owner enters the key again (never locked).
- **Web** (`App_Data/Keys` or `DataProtection__KeysPath`): signs the sign-in and antiforgery cookies. If lost,
  everyone is signed out once.

Rules:

1. The IIS app-pool identity must be able to **write** the folder (MonsterASP: check folder permissions in the
   file manager).
2. The folder must **survive deploys**. Prefer a `DataProtection__KeysPath` outside the published site folder; if
   it is inside (`App_Data`), make sure Web Deploy / FTP publish does not delete extra files (Web Deploy: "Leave
   extra files on destination" / exclude `App_Data`).
3. **Back it up** (download the folder) after the first start and after each 90-day key rotation. The files are
   secrets: keep backups private, never in git (`App_Data/` is git-ignored).
4. The Api and Web rings stay in separate folders (`Keys` and `Keys/Api`); do not point both at one folder.

## Precedence: web.config vs panel

- The release writes the settings into the site package's `web.config` as `<aspNetCore><environmentVariables>`:
  `Api__BaseUrl` and `FrontendBaseUrl` (from `SITE_URL`, at build time), and, only in the deploy job right
  before upload, `ConnectionStrings__DefaultConnection`, `JwtSettings__SecurityKey` and `Platform__*`
  (from the secrets in [ci-cd.md](ci-cd.md)). Uploaded artifacts never contain a secret; only listed names are allowed.
- `web.config` values win over the panel/app pool and over `appsettings.json`, and each deploy replaces
  `web.config`. So set nothing on the panel; change a secret or variable in GitHub and re-run the release.

## Setting variables by hand (manual deploy only)

1. Control panel → your site → look for **Environment variables** / **Application settings** and add each
   variable there (name with `__`).
2. If the panel has no such screen, edit the **deployed** `web.config` on the server (not in the repo) and add
   them inside `<aspNetCore ...>`:

   ```xml
   <environmentVariables>
     <environmentVariable name="ASPNETCORE_ENVIRONMENT" value="Production" />
     <environmentVariable name="ConnectionStrings__DefaultConnection" value="..." />
   </environmentVariables>
   ```

   A re-publish overwrites `web.config`; keep a private copy of these lines. Never put secrets in the repo.
3. Recycle the app pool, then open `/health/ready` (should say `Healthy`) and read the start-up log for
   configuration warnings or the error list.

## Health and monitoring

- `/health/live`: the process answers. `/health/ready`: the database answers. Point an uptime monitor at
  `/health/ready` on the Api.
- At start-up in Production the Api logs **Critical** if the database is behind the code's migrations
  (see [deployment.md](deployment.md)).
