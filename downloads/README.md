# Latest manual Azure UAT package: v0.21.2

Download **[ORBIT-UAT-0.21.2-dotnet10-win-x86.zip](ORBIT-UAT-0.21.2-dotnet10-win-x86.zip)** using **Download raw file** or **View raw** while signed in. Repository-wide Code → Download ZIP is source code, not a deployment package.

Source `5060935d9c229ab30fc5a331672ea75e8c7ef108`: self-contained ASP.NET Core 10, Windows x86. Corrects the RedEye duplicate-check parser: the published hash-list property is optional, so empty response objects and absent/null lists are accepted, alongside validated wrapped/direct hash arrays. Every returned hash must match a requested SHA-256 or MD5 hash. Error/ambiguous payloads still stop before upload and now show value-free response-shape diagnostics in the portal. Duplicate checking is not bypassed.

**98 native tests** and both transfer browser workflows passed using simulated services. Customer UAT confirmed the previous failures occurred at the duplicate check before upload. The actual live response payload was not accessible; live retry verification remains pending.

Deploy through the existing Kudu ZIP process, restart and confirm `/api/health` shows **0.21.2**. Retain all existing settings, encryption key, data, key ring and `Orbit__EnableFileTransfers` value. Hard-refresh the browser, open Transfers, review the existing Not uploaded batch and confirm a retry. If expired, prepare a fresh preview. If blocked, copy the visible message/response shape and phase; no terminal or vendor API access is required.

[Transfer instructions and compatibility notes](../docs/FILE_TRANSFERS.md).

SHA-256: `dbbd4a13f5004923c8657d9551e493f97b177f64350840d888357d6dcf7de161`.

Previous packages remain in Git history. This directory contains the current package.
