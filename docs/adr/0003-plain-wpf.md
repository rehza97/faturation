# ADR 0003 - Plain WPF with hand-written view-models (no MVVM library)

- **Status:** accepted by the project owner on 2026-12-21
- **Date:** 2026-12-20

## Context
Libraries such as CommunityToolkit.Mvvm remove boilerplate with code generators, which hides code from the reader.

## Decision
Use plain WPF: a small `ViewModelBase` and `RelayCommand` written in the repository, so every line is visible and debuggable.

## Consequences
More lines per screen, but nothing is generated or hidden. Revisit if the boilerplate becomes a real burden.
