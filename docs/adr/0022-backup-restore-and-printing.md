# ADR 0022 - Backup, restore, and printing on a real printer

- **Status:** accepted; the owner chose to start step 4 with these two, the details under "Decision" are mine
- **Date:** 2026-12-25

## Context
A shop that loses its PC must be able to go on with another one. ADR 0010 locks the database key to the PC and gives the owner a recovery code for that case. ADR 0006 asks for a backup before every change of the database structure. The reference program has "Sauvegarder" and "Récupérer", but they are greyed in its demo, so what follows is my own design; only the menu places and the setting for the USB key follow it.

## Decision: backup
- **One file, still encrypted.** A `.fcsauv` file holds the encrypted database, its key locked with the recovery code, and a short description (shop name, date, structure version, SHA-256). Only the shop name and the date can be read without the key.
- **Made while the shop works,** with SQLite's own online copy. The copy is opened and checked before it counts.
- **Three occasions:** once a day by itself, when the owner asks, and before a new version changes the database (if that backup fails, the service stops and the database is untouched). Kept: 14 daily, 5 manual, 3 of each safety kind.
- **The copy to a USB key is made by the App,** with the rights of the person, and read again to compare its hash. The service never opens a path that somebody chose; it works in its own folders only.
- **A reminder** stays in the owner's bottom bar when nothing was copied away from the PC for a week.

## Decision: restore
- **The shop is replaced in one transaction.** The backup is copied into the open database by SQLite: whole or not at all. No file is exchanged and the key files never change.
- **Everything is checked first:** hash, key, soundness, structure version. An older backup is brought up to date before it replaces anything. A backup from a newer program is refused.
- **The present shop is backed up just before,** so a restore can itself be undone.
- **Nobody else works meanwhile.** Other requests are refused at once; afterwards everybody signs in again.
- **Another PC:** the first screen offers "Restaurer une sauvegarde". The recovery code opens the backup, and the data is encrypted again with the key of the new PC, which has its own new recovery code.
- Only the owner may back up or restore, except on a PC that has no shop yet.

## Decision: printing
- **The ticket is shown before it is printed, or goes straight to the printer:** the setting "Voir le ticket avant de l'imprimer" decides (asked by the owner; on at first). In both cases it goes to the printer chosen in the settings without the Windows print window, and before the other papers. Without a chosen printer, or when it does not answer, the ticket is shown and a sentence says why. The sale is already saved by then.
- **It fits what the printer can reach.** The ticket is moved and, if needed, made narrower. A ticket longer than the printer's paper goes on after a whole line.
- Other documents still go through the preview and the Windows print window.
- The words "document d'essai" are gone from the foot of the pages.

## Consequences
- An old backup needs the recovery code of the PC it was made on. After a move to a new PC, both codes must be kept.
- If the database is so damaged that the service cannot start, the restore window cannot be reached. The data folder must be moved aside first; the program then starts as new and offers the restore.
- A shop without its recovery code cannot be opened on another PC. That is the price of the encryption.
