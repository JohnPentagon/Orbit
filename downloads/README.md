# Latest manual Azure UAT package: v0.22.3

Download **[ORBIT-UAT-0.22.3-dotnet10-win-x86.zip](ORBIT-UAT-0.22.3-dotnet10-win-x86.zip)** using **Download raw file** while signed in.

Source `45be19e21ca144213445c0cecf2b17e753e453cf`. Self-contained .NET 10, Windows x86. Profiles for the same connection pair but a different saved source configuration are marked unavailable before preview. The backend retains exact scope checking and now separates source-scope, deleted-profile and connection-pair errors with actionable messages. No mapping is silently retargeted.

110 native tests and the browser renewal/routing/scope-selection workflow passed with simulated vendors. No live uploads were sent. Live bucket acceptance remains pending.

Deploy via Kudu, restart, confirm `/api/health` shows 0.22.3 and refresh the browser. Preserve all environment settings, encryption key, persistent database and key ring. No settings or schema changes.

To proceed: save a mapping for the current connection scope in Mappings, or restore the original source configuration. For a manual one-file test select No mapped metadata and supply the bucket-required upload keys explicitly. Review the preview before copying.

[Testing checklist](../docs/TESTER_CHECKLIST.md) · [RedEye upload review](../docs/REDEYE_UPLOAD_REVIEW.md).

SHA-256: `feadbbf33ce570d84655b9078e7f50af3ea6f4971a330f7f63811a4c068aa37b`.
