# ADR 0004 - Minimum Windows version

- **Status:** accepted by the project owner on 2026-12-21: option 1, Windows 10 and 11 only
- **Date:** 2026-12-20

## Context
The blueprint lists Windows 7 SP1 as a legacy target. It is out of support by Microsoft, so TLS and certificate stores may be outdated, and the SQLCipher native library may not load.

## Options
1. **Windows 10 and 11 only (recommended).** Simplest, safest TLS, widest tooling.
2. Windows 8.1 as well - adds risk for little gain.
3. Windows 7 SP1 as well - needs a bundled-prerequisite installer, certificate/TLS testing on real VMs, and may force a native-build alternative.

## Decision
Windows 10 and 11 only. Windows 7 and 8/8.1 are not supported; the installer refuses to run without .NET Framework 4.8.

## Consequences
Choosing option 3 increases P0 and P7 effort and keeps a known security risk (the blueprint says the OS is "a compatibility target, not a security guarantee").

