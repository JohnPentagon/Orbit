# Latest manual Azure UAT package: v0.22.4

Download **[ORBIT-UAT-0.22.4-dotnet10-win-x86.zip](ORBIT-UAT-0.22.4-dotnet10-win-x86.zip)** using **Download raw file** while signed in.

Source `21d47c295c90becd035880d8b30f30c515a277bc`. Self-contained .NET 10, Windows x86. Upload errors now support detail/description, nested validation errors, arrays, JSON strings and plain-text responses with credential and URL redaction. Empty or unreadable responses report format and size; HTML is not displayed. The upload payload is unchanged; this release does not establish or fix the live HTTP 400 cause. Customer confirms title extensions are allowed.

117 native tests passed using simulated vendors. No live uploads were sent. Historical discarded response bodies cannot be recovered.

Deploy via Kudu, restart, confirm `/api/health` shows 0.22.4 and refresh the browser. Preserve environment settings, encryption key, persistent data and key ring. No settings or schema changes.

Reconcile the existing rejection in RedEye using the portal's review action. Then load a fresh approved one-file preview and confirm one copy to obtain the improved rejection detail or verified result. Do not repeatedly retry unchanged payloads. See [testing checklist](../docs/TESTER_CHECKLIST.md).

SHA-256: `59c6ddb6dc14dc7ec7b8eb1b4de52197cefdf82cb73c0ca3336737f8a46ac3d0`.
