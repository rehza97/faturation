# ADR 0007 - Error-report queue: claim a report with an exclusive-create marker

- **Status:** accepted
- **Date:** 2026-12-21

## Context
Error reports are written to a folder (`ProgramData\Facturation\error-queue`) so they survive crashes, restarts and being offline.
Two programs on the same PC - the App and the Service - may both try to upload that folder. A report must not be sent twice.

## Options considered
1. **Rename the report to `.sending` to claim it.** Natural and common. **Rejected after measuring:** on the development machine
   (Windows 11, .NET Framework 4.8), two threads renaming the same file were both told "success" for ~95% of files (588 successes for
   300 files in one run), so a rename cannot be used as a lock here.
2. **Create a marker file `X.json.claim` with `FileMode.CreateNew`.** Creating a file that must not exist is atomic. Measured:
   3 racing threads, 400 names, exactly 400 successes.
3. A cross-process mutex around the whole queue. Works, but one stuck process blocks the other, and it hides what is happening.

## Decision
Option 2. The marker holds the claim time as text; a marker older than 10 minutes (crashed uploader) is removed by the next uploader.
Delivery deletes the report first and the marker second. A caller that wins the marker re-checks that the report still exists.
Claim time is stored in the marker's content, not taken from file timestamps, so tests with a fake clock behave like production.

## Consequences
- Exactly-once upload between App and Service is covered by `ReportQueueTests` and `ReportUploaderTests` (run repeatedly, not once).
- A crash between a successful upload and deleting the report resends it after the 10-minute timeout. The cloud groups by fingerprint,
  so the cost is one extra count, not corrupt data.
- Do not rely on `File.Move` failing for a missing source anywhere else in the code base without testing it under contention.
