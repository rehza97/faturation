# ADR 0002 - Five projects with one-way dependencies

- **Status:** accepted
- **Date:** 2026-12-20

## Context
The system has one authoritative database on the main PC and several cashier PCs. The code must stay easy to follow and impossible to bend by accident.

## Decision
Five projects: Core, Contracts, Data, Service, App. References only point one way (see `docs/ARCHITECTURE.md`).
The App references only Contracts, so a screen can never open the database or apply a business rule itself.
A test fails the build if a project gains a forbidden reference.

## Consequences
A little more ceremony (messages in Contracts, handlers in Service) in exchange for clear boundaries and a single place for each rule.
