# Latest manual Azure UAT package: v0.22.2

Download **[ORBIT-UAT-0.22.2-dotnet10-win-x86.zip](ORBIT-UAT-0.22.2-dotnet10-win-x86.zip)** using **Download raw file** while signed in. Repository-wide Code → Download ZIP contains source rather than the deployment package.

Source `a093ccfcad3d2a7d52cb27e64638c677e8ae35c7`. Self-contained ASP.NET Core 10, Windows x86.

This release documents the official RedEye upload options and actual file route, brings recovery controls into the affected file's review panel, and uses readable upload field and phase labels. The current transport remains binary multipart upload through temporary App Service memory. No staging folder, storage service or new environment settings are needed. Signed-URL pull is a documented alternative, not enabled by this release.

109 native tests and four browser workflows passed using simulated vendors. Live bucket metadata validity, permissions and end-to-end upload acceptance remain unverified. This release does not claim to resolve the previous HTTP 400. Unresolved receipts still require reconciliation before another upload.

Deploy through Kudu, restart and confirm `/api/health` shows **0.22.2**. Preserve all environment settings, encryption key, persistent data and key ring. Existing transfer enablement remains required.

[RedEye upload review](../docs/REDEYE_UPLOAD_REVIEW.md) · [Transfer testing and recovery](../docs/FILE_TRANSFERS.md).

SHA-256: `e88cece7d06cbe7cfea7be27b7c06c0af0401411983c6e89794bc042b720a55f`.

Previous packages remain in Git history.
