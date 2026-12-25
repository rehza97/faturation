# Installer (Inno Setup)

One `FacturationSetup.exe`, three modes chosen in the wizard (blueprint 3B): **Combined**, **Server only**, **Client only**.

## Build
```
installer\build.ps1 -ServerAddress https://shop.example.com -ServerPublicKey <key>      -> dist\FacturationSetup-<version>.exe
```

The key is what `https://<server>/api/v1/updates/public-key` answers. A release for shops needs both values. The version is in `Directory.Build.props`.

## Installing over an earlier version
The service and the program are stopped first, and the service is started again at the end, also when the installation was broken off.
The updater of the program (ADR 0026) runs it with `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`.

## What it does
| Step | Server / Combined | Client only |
|---|---|---|
| Checks .NET Framework 4.8 | yes | yes |
| Copies the service / the app | service | app + shortcuts |
| Asks the cloud address (https only, optional) | yes | yes |
| Writes `installation.id` (a Windows GUID) and `settings.json` - **only if missing**, so upgrades keep both | yes | yes |
| Folder rights (see below) | yes | yes |
| Locks the database folder with `icacls` | yes | - |
| Registers and starts the `FacturationService` Windows service (automatic start) | yes | - |

## Folder rights (`C:\ProgramData\Facturation`)
| Path | Users (cashiers) | SYSTEM + Administrators |
|---|---|---|
| root, `settings.json`, `installation.id` | read | full |
| `logs\`, `error-queue\` | write | full |
| `data\` (database) | no access | full |

## Uninstall
Removes the program and the service. **Shop data is never deleted** (`ProgramData\Facturation` stays).

## Status
- Compiles. The `icacls` lock-down command was tested on a throwaway folder. **The installer itself has not been run end to end** (it registers a service and changes permissions; test it on a clean Windows 10/11 VM, E64-E66, E111-E112).
- The service runs as LocalSystem for now. P1 may switch it to a dedicated service account.
- Not built yet: the pairing step for client PCs, code signing, .NET prerequisite download for Windows 7/8 (ADR 0004).
