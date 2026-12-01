# Latest manual Azure UAT package: v0.22.1

Download **[ORBIT-UAT-0.22.1-dotnet10-win-x86.zip](ORBIT-UAT-0.22.1-dotnet10-win-x86.zip)** using **Download raw file** or **View raw** while signed in. Repository-wide Code → Download ZIP is source code, not a deployment package.

Source `1771aba4cbd2ea42f588fd5b7a4eb65138ffce91`: self-contained ASP.NET Core 10, Windows x86. Exposes bounded, credential/URL-redacted RedEye JSON error detail, distinguishes prior-attempt blocks, and adds Open earlier blocking attempt. An owner can review a recorded HTTP 400 with no returned artefact ID, confirm absence in RedEye and recheck hashes before releasing only that owned receipt for a fresh preview. Resolution sends no upload. Other uncertain outcomes and returned artefact IDs cannot use this action. New attempts must reclaim receipts atomically under their own IDs.

The owner confirmed DRAWING_NUM/TITLE alias routing was unticked. Re-enable it when using the supplied add-in convention, but also provide actual mapped or constant values. This does not independently establish the live HTTP 400 cause; the next validation detail is needed. No blind automatic retry or general unresolved-upload bypass is added.

**109 native tests** and four browser workflows passed using simulated vendors. Live payload correction/upload acceptance remains pending.

Deploy through Kudu, restart and confirm `/api/health` shows **0.22.1**. Retain all settings, transfer enablement, encryption key, data and key ring. Inspect A001/A002's existing attempts before copying again: reconcile any actual artefact/revision; only confirm absence when checked. Then correct routing, reload source files and create a new reviewed one-file preview.

[Transfer rejection and recovery instructions](../docs/FILE_TRANSFERS.md).

SHA-256: `f1f281b43f6b2bc176630248e08c3e64a31646d40b3f08930a8761a1069fc273`.

Previous packages remain in Git history. This directory contains the current package.
