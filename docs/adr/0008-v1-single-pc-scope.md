# ADR 0008 - Version 1 runs locally on ONE PC

- **Status:** accepted by the project owner on 2026-12-21
- **Date:** 2026-12-21

## Context
The blueprint describes one main PC plus several cashier PCs on a LAN. That is the largest and riskiest part of the system
(TLS server, device pairing, version handshakes across PCs, host-first updates, remote seats).
The owner confirmed that **v1 may be local and used on one PC only**.

## Decision
- **v1:** one PC runs everything - the Windows service (database owner) and the App, talking over the local named pipe. Several *users*
  (cashier, manager, owner) may sign in on that PC; there is only one *machine*.
- **Kept in v1 on purpose:** the Service + App split (ADR 0002) and the command pipeline. They cost little now and make the LAN
  version an *addition* (a TLS listener beside the pipe) instead of a rewrite. Nothing in v1 may assume "the App is the only client".
- **Deferred to v2 (multi-PC):** TLS LAN server, terminal pairing (E112-E118), client-only installer mode, several seats per licence in
  practice, client error reports routed through the main PC, host-first update ordering across PCs, remote-cashier connection state.
- **Confirmed by the owner on 2026-12-21:** the cloud parts that already exist (licence activation, error reporting, release manager, VPS backup)
  stay in v1, because they concern the one PC's relationship with the vendor, not the LAN.
  v1 licences are sold with **1 seat**. Licensing, error reports, update checks and VPS backup all ship in v1.

## Consequences
- Less to build and to test before the first shop can use the software.
- The installer keeps its three modes in the script, but only **Combined** is supported and tested in v1.
- Each deferred item is listed in `docs/BACKLOG.md` under "Deferred to v2" so it is not forgotten.
