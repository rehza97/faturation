# ADR 0010 - Where the database key lives and how it is recovered

- **Status:** accepted
- **Date:** 2026-12-23

## Context
The shop database is encrypted (SQLCipher). The key must not sit in clear next to the file (test E01), a missing or wrong key must
never lead to a new empty database replacing the real one (E02), and a replacement PC must still be able to open a restored copy
(E58, E59). Windows DPAPI keys are tied to one machine, so DPAPI alone cannot give a replacement PC access.

## Options considered
1. Key typed by the owner at every start - safe, but unusable at a shop counter and the service could not start by itself.
2. Key only in DPAPI - simple, but a dead disk or a new PC means the data is lost for good.
3. Key in DPAPI **plus** a second copy locked with a recovery code the owner keeps on paper - chosen.

## Decision
- A random 32-byte key is made on the first start. It is passed to SQLCipher as its base64 text (a passphrase, which SQLCipher stretches itself).
- `db.key`: the key locked with DPAPI (machine scope, fixed extra value). The data folder is readable by SYSTEM and Administrators only.
- `recovery.wrap`: the same key encrypted with AES-256-CBC under a key stretched from the recovery code (PBKDF2-SHA256, 200 000 rounds),
  with an HMAC-SHA256 checked before decrypting. .NET Framework 4.8 has no AES-GCM, so encrypt-then-MAC is used.
- The recovery code is 32 random bytes in Base32, in groups of 4, with a check group so typing mistakes are caught early.
  It is never stored in clear. Until the owner confirms they wrote it down it is kept DPAPI-locked in `recovery-pending.dat`.
- Start-up rule: if `shop.db` exists and `db.key` is missing or unreadable, the service stops and changes nothing.
- On a new PC the owner restores the data folder, types the code, and the key is locked again for that PC.

## Consequences
- Losing both the PC and the paper code means the data cannot be opened. The first-run screen must make the owner confirm the code.
- Backups (later step) can be encrypted with the same key and still be restored on a new PC through the recovery code.
- Not done yet: changing the key (rotation), and a check on a real clean PC that the installer's folder permissions hold.
