# ADR 0012 - Users, sign-in, lockout and sessions

- **Status:** accepted
- **Date:** 2026-12-23

## Context
Every change to shop data needs to know who is asking and what they may do (blueprint section 4, tests E05, E09, E111, E117).
The shop counter needs sign-in that is quick for cashiers and safe for the people who can create users or restore data.

## Decision
- **Secrets:** owners and managers use a password of at least 8 characters. Cashiers use a PIN of 4 to 6 digits; one repeated digit and straight runs (1234, 4321) are refused. (Chosen with the owner on 2026-12-23.)
- **Storing:** PBKDF2-SHA256 with a random salt, stored as `pbkdf2-sha256$rounds$salt$hash`. Rounds: **100 000** by default (the owner confirmed on 2026-12-23: keep it as it is). 600 000 (the usual advice for SHA-256) took about 1.7 s on the development PC because .NET Framework 4.8 is slow at it; 100 000 takes about 0.27 s. The database is encrypted and its key is protected (ADR 0010), so the hashes are a second layer, and a short PIN cannot be saved by more rounds anyway: the lockout is what protects it. Each hash carries its rounds, so the number can be raised later without breaking anyone.
- **Lockout:** 5 wrong answers in a row lock the account for 5 minutes; each further lockout doubles (10, 20, 40) up to 60. A right answer resets the count. The counters live in the database, so a restart does not clear a lockout. A locked account refuses even the right secret.
- **Names are not secrets** in a shop, so a locked account says how long to wait. An unknown name and a wrong secret get the same answer and both run one hash check. The name typed for an unknown user is NOT written to the audit trail (it may be a password typed in the wrong box).
- **The sign-in screen lists the active names** (2026-12-25, asked by the owner after a new user did not show there). It is answered without a session, through the local pipe only, and gives names only: no role, no lockout, no deactivated user.
- **Sessions:** a random 32-byte token held only in the service's memory (a restart signs everybody out). Idle timeout 30 minutes (restarts on every request), absolute limit 12 hours. On EVERY request the user is read again from the database, so a deactivated or demoted user is refused or limited at their next request (E09).
- **First run:** `FirstRunSetup` creates the shop and its owner in one transaction, only while no shop exists (E111). It is not a pipeline command because nobody can be signed in yet.
- **User management** goes through the command pipeline (ADR 0011): `CreateUser` and `DeactivateUser` (owner), `ChangePassword` (own account, needs the current secret). The last active owner cannot be deactivated. Users are never deleted.
- **Secrets in commands:** `CommandRequest.Secret` carries a new password or PIN. It is left out of the request fingerprint and never stored, audited or reported, so the retry receipt never holds a fast hash of a password.
- The slow hash check runs outside any write transaction, so a sign-in never holds up a sale being saved.

## Consequences
- Not done yet (see BACKLOG): owner unlocks an account, owner resets another user's password, "forgot the owner password" path, a throttle per PC against guessing many names, re-making old hashes at sign-in, forcing a new user to change the first PIN, and the screens and the pipe (step 4).
- `ChangePassword` with a wrong current secret is refused but does not count toward the lockout (the refused command is rolled back). A person already signed in on an unattended screen could guess the current PIN there. The idle timeout limits the exposure; counting these failures is in the BACKLOG.
- A retry with the same command id but a different `Secret` is not noticed as a changed request (the secret is outside the fingerprint).
