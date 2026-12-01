# Latest manual Azure UAT package: v0.21.1

Download **[ORBIT-UAT-0.21.1-dotnet10-win-x86.zip](ORBIT-UAT-0.21.1-dotnet10-win-x86.zip)** using **Download raw file** or **View raw** while signed in. Repository-wide Code → Download ZIP is source code, not a deployment package.

Source `e6a7694ec3a692ee3ea22a088a1db5b3a9a98786`: self-contained ASP.NET Core 10, Windows x86. Fixes the transfer portal's unconditional JSON parsing: empty/non-JSON server or gateway responses now show a useful HTTP error, reload transfer history, clear confirmation and never retry an upload automatically. If history is unavailable, stale copy controls are removed. Active requests stay blocked. File statuses are shown in batch summaries, and unresolved latest batches open automatically. Unexpected server failures record safe phase/reference diagnostics and pre/post-upload outcomes.

**86 native tests** and three browser workflows passed using simulated services. The original live transfer's underlying cause remains unconfirmed. This patch improves error handling and exposes the recorded outcome; it does not claim the original file was copied or failed.

Upload through the existing Kudu ZIP deployment, restart and confirm `/api/health` reports **0.21.1**. Preserve all existing settings, including `Orbit__EnableFileTransfers`, encryption key, data path and key ring. Open **Transfers → Refresh history** and inspect the existing batch before making another copy. Report its status, phase and reference if blocked; no credentials or document contents are needed.

[Transfer setup and response recovery notes](../docs/FILE_TRANSFERS.md).

SHA-256: `f20f335b4081b637b09a472c2b200caa18ff4429fc1c1b6338eb41d0a7069a85`.

Previous packages remain in Git history. This directory contains the current package.
