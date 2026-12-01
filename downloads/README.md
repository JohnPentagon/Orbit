# Latest manual Azure UAT package: v0.22.0

Download **[ORBIT-UAT-0.22.0-dotnet10-win-x86.zip](ORBIT-UAT-0.22.0-dotnet10-win-x86.zip)** using **Download raw file** or **View raw** while signed in. Repository-wide Code → Download ZIP is source code, not a deployment package.

Source `ac9f6b7ec7ceaf2ccac051cc3f136c7fd45625f7`: self-contained ASP.NET Core 10, Windows x86. Adds reviewed TARGET_GROUP/WORKFLOW upload routing, optional DRAWING_NUM/DRAWING_TITLE mapping aliases, fileHash plus independent SHA-256/MD5, and PDF/DWG/DXF content types. Routing keys are checked against destination groups/workflow/core identity rather than incorrectly requiring them to remain as ordinary metadata. No bucket-specific names or credentials from the supplied example are embedded.

Expired previews are explicitly marked and cannot be copied. **Reload files for fresh preview** performs reads only, reselects still-available unuploaded files and restores known routing/profile choices. Re-enter additional constant/path keys, review the selections and prepare a new preview; confirmation is reset. Old attempt messages remain in history. Uncertain uploads require reconciliation instead of a replacement copy. The v0.21.2 optional duplicate-result compatibility is retained.

**103 native tests** and three browser workflows passed using simulated vendors. Customer live upload/routing verification remains pending.

Deploy through Kudu, restart and confirm `/api/health` shows **0.22.0**. Retain all existing settings, data, encryption key, key ring and file-transfer enablement. Hard-refresh, review the expired batch, select **Reload files for fresh preview**, choose the appropriate group and exact workflow value, review per-file identity mappings and create a fresh preview before testing one file.

[Transfer instructions and routing/renewal notes](../docs/FILE_TRANSFERS.md).

SHA-256: `29d154d451dbdb8bb368424309c2d7b35c722be90057b3037f466e912377ce1b`.

Previous packages remain in Git history. This directory contains the current package.
