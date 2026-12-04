# Latest manual Azure UAT package: v0.23.0

Download **[ORBIT-UAT-0.23.0-dotnet10-win-x86.zip](ORBIT-UAT-0.23.0-dotnet10-win-x86.zip)** using **Download raw file** while signed in.

Source `0032b4275fa47dc0c39b39a4c306d3a75f74cee8`. Self-contained .NET10, Windows x86. Adds bucket upload-rule profiles saved separately per project/RedEye connection, exact metadata aliases, supported operations, required inputs and optional expected workflow-ID verification. Profiles bind connection configuration/generation; changing them invalidates unexecuted previews. They do not modify or execute vendor scripts.

126 native tests and five browser workflows passed with simulated vendors. Live acceptance remains pending; no customer files uploaded during development.

Deploy via Kudu, restart, confirm `/api/health` shows 0.23.0 and refresh the browser. Preserve settings, transfer enablement, encryption key, persistent data and key ring. No new settings, resources or schema migration.

In File transfers choose the destination connection, expand Set up bucket upload-rule profile, and select Supplied FlagFromMeridian script — create new. Enter/review the bucket label, required keys and expected workflow ID 5333 against that actual script, confirm and save. Select Create new, then map/provide each document's number/title and select the group. Preview must contain FlagFromMeridian=Information, TargetGroup, DRAWING_NUM and DRAWING_TITLE. Legacy routing keys are not automatically added. Resolve existing rejected/uncertain receipts before copying again; profile changes do not release them.

Revise is omitted because the supplied script overwrites its revision action. No independent create-only guarantee is claimed: RedEye runs its configured script. [Full configuration guide](../docs/REDEYE_BUCKET_PROFILES.md) · [UAT checklist](../docs/TESTER_CHECKLIST.md).

SHA-256: `e5ce0b87f4df94eafab6b0003c79d823ada67041e86976d936b594693ca78392`.
