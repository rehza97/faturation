# Licensing API (what the desktop service calls)

Base: `/api/v1`. All three calls are rate-limited (20/min per address). Errors look like `{"detail": {"code": "<code>"}}`.
Policy behind it: `docs/adr/0006-product-policies.md`. Code: `cloud/api/app/services/licensing.py`.

## Lifecycle
1. Admin creates a **customer**, a **plan**, then a **licence** from the plan. The response contains the **activation key**
   **once**. Only its hash is stored. A lost key is replaced with "rotate secret" ("Nouvelle clé" in the panel).
   Its form is `ABCDE-FGHJK-LMNPQ-RSTUV`: 20 signs without I, O, 0 or 1, about 100 bits. Small letters, spaces and missing dashes make no difference.
   Keys given out before 2026-12-29 (`<license_id>.<secret>`) still work, exactly as written.
2. The shop owner types the key into the app. The service calls `activate`.
3. The service stores the **device credential** (DPAPI-protected) and the **entitlement**, and verifies the signature offline.
4. Whenever online (start-up, reconnect) the service calls `validate` to refresh the entitlement.
5. Moving to a new PC: the old one calls `deactivate`, or the helpdesk revokes the device in the admin panel.

## End dates
A month is a calendar month: 12 months sold on 29 December end on 29 December of the next year, and one month after 31 January is the last day of February.
Renewing adds the months after the present end, or from today when it has passed. Licences sold before 2026-12-29 keep the end date they were given (30 days a month).

## Calls
| Call | Headers | Body | Success |
|---|---|---|---|
| `POST /licenses/activate` | - | `activation_key`, `installation_id` (8-64 chars), `public_identity` (machine fingerprint hash), `pc_name` (Windows name, optional) | `device_id`, `device_credential` (shown once), `entitlement {statement, signature}`, `public_key` |
| `POST /licenses/validate` | `X-Installation-Id`, `X-Device-Credential` | optional: `pc_name`, `backup_is_off` | `entitlement {statement, signature}` |
| `POST /licenses/deactivate` | same | - | 204 |

Activating the same `installation_id` again is safe (one seat) and **rotates the device credential**; store the newest.

## Updates (activated PCs only)
| Call | Headers | Answer |
|---|---|---|
| `GET /updates/check?version=x.y.z` | `X-Installation-Id`, and `X-Device-Credential` so the version is noted for the helpdesk | `update` (null when up to date), `manifest` (the exact text that was signed), `signature` |
| `GET /updates/download/{version}/{name}` | same + `X-Device-Credential` | the installer; its size and SHA-256 are in the manifest |
| `POST /updates/events` | - | 202; what happened: `notified`, `download_started`, `downloaded`, `download_failed`, `installed`, `install_failed` |

A plan with `updates_until_term_end` gets no version released after its end date, except security fixes and mandatory versions.

## Backups and error reports (ADR 0030)
| Call | Headers | Answer |
|---|---|---|
| `POST /backups` (the body is the file) | `X-Installation-Id`, `X-Device-Credential`, `X-Backup-Sha256`, `Content-Length` | `backup_id`, `known` (true when the server had it already) |
| `GET /restores/{secret}` | - | the file, while the address is valid |
| `POST /telemetry/errors` | `X-Installation-Id`, `X-Device-Credential` (optional) | 202; without the headers the report counts for nothing automatic |

A refused backup: `backup_too_large` (413) and `backup_unreadable` (422) are final for that file; anything else is tried again after an hour.

## Error codes
| Code | HTTP | Meaning / what the app does |
|---|---|---|
| `invalid_activation` | 403 | Wrong, malformed or unknown key (deliberately indistinguishable). Ask the owner to re-check the key. |
| `seat_limit_reached` | 409 | All seats used. Tell the owner to free one. |
| `installation_active_elsewhere` | 409 | This installation is active on another licence. Contact support. |
| `license_suspended` / `license_revoked` | 403 | Licence switched off by the vendor. Show the message; do not delete data. |
| `invalid_device` | 403 | Credential does not match. Re-activate with the key. |
| `device_revoked` | 403 | This PC was deactivated or revoked. Re-activate if a seat is free. |
| `plan_inactive` / `license_has_no_plan` | 409 | Admin-side problems; contact support. |

An **expired** licence still validates (HTTP 200). The PC applies the plan's `expiry_mode` itself - the server does not refuse it.

## The signed entitlement
`statement` is canonical JSON (sorted keys, no spaces). `signature` is base64 Ed25519 over the statement's UTF-8 bytes; verify with `public_key`.
The values in the entitlement are the terms the licence was **sold with**, not the plan's current values. Editing a plan does not change
licences already sold; the owner can apply the new terms to one licence deliberately (admin endpoint `apply-plan-terms`).

Fields (v2): `license, device, install, plan, seats, expires_at (null = perpetual), expiry_mode, post_expiry_grace_days,
offline_grace_days, updates_until_term_end, entitlement_version, issued_at`.
