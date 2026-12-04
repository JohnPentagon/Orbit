# RedEye bucket upload-rule profiles — v0.23.0

Upload rules vary by bucket. A profile is a reviewed description of one bucket's inputs, saved per organisation/project/RedEye connection. It is separate from a field-mapping profile. ORBIT stores data, not JavaScript, and never executes or modifies the vendor script.

## Configure in the portal

1. Open File transfers and choose the RedEye destination connection.
2. Expand Set up bucket upload-rule profile. Choose a starting template and enter the bucket name/identifier. This label is an operator reference, not an API discovery or proof of the actual bucket identity.
3. Review exact case-sensitive keys, required inputs, operation labels/values, and optional expected destination workflow ID. Each operation line uses Display name=Rule value. A blank workflow key means the script decides; zero expected workflow ID means workflow ID is not verified.
4. Confirm the contract matches that connection's current bucket rules, then Save bucket profile. This saves locally in ORBIT and sends no vendor request.
5. Load destination options and choose the upload operation. Use a saved mapping for per-file number/title values, or explicit additional upload metadata for a one-file test. Select the destination group. Preview shows the resulting exact keys and values.
6. Review and explicitly confirm a copy. Missing required keys cannot be bypassed by Skip quality validation.

The existing connection/run roles still apply. Saving a profile requires connection permission and project access; copying requires connection and run permissions. Existing CSRF checks cover the save endpoint. Stale profile-editor saves are rejected by expected profile version and connection generation.

## Template for the supplied script

- Document number/title: DRAWING_NUM / DRAWING_TITLE.
- Group: TargetGroup (not TARGET_GROUP).
- Operation: Create new sends FlagFromMeridian=Information automatically.
- Workflow input: blank, because the active script ignores Workflow and uses fixed drawing workflow 5333. The template sets expected workflow ID 5333 for destination verification. Review that ID for the actual bucket before saving, including for document uploads.
- Required inputs: DRAWING_NUM, DRAWING_TITLE, TargetGroup, FlagFromMeridian. Number/title are also enforced for all saved profiles.
- No duplicate manually entered FlagFromMeridian or TargetGroup is needed when the operation/group controls supply it. Conflicts are rejected before upload.
- Revise is omitted: the supplied branch overwrites create.newRevision with create.newArtefact. Correct/review the vendor rule before enabling any revision operation.
- Explorer is omitted from the default template because it hardcodes a different group and no workflow; it needs its own reviewed contract rather than inheriting the Information expectations.

A name such as Create new is a description of the reviewed bucket branch, not a vendor-enforced create-only transaction. RedEye executes its script and chooses the actual artefact/revision outcome. This release neither fixes that script nor independently guarantees create-only behaviour.

## Binding, history and recovery

Profiles are not automatically shared across connections, projects or organisations. Their saved connection configuration digest and generation bind them to the reviewed connection. Changing credentials/settings requires profile review/save again, even if the operator believes it is the same bucket. The API does not discover bucket scripts; rule changes made in RedEye must be reflected by an operator updating the ORBIT profile.

New previews snapshot the profile and operation and bind its version. Adding/changing the profile invalidates older unexecuted copy previews. Uncertain uploads can still be reconciled against their historical reviewed payload; changing profiles never releases a transfer receipt or sends a new upload. Existing connections without a profile retain the previous routing behaviour until an operator saves one.

Original bytes, duplicate checks, explicit copy confirmation, outcome tracking, hash verification, identity/group verification and credential redaction remain in place. Custom identity/routing keys are treated as rule inputs and verified through the corresponding destination fields rather than assumed to be ordinary persisted metadata. A supplied expected workflow ID is checked after upload; mismatch becomes Uploaded — review required, and recheck does not upload the file again.

## Deployment

Manual Windows x86 .NET10 package v0.23.0. No new settings, paid resources, schema migration, Entra permissions or encryption changes. Preserve existing environment settings, transfer enablement, FileUat database and key ring. New profiles are generic records in the existing database.

Live acceptance remains pending. This work used simulated Autodesk/RedEye responses and did not upload customer files or modify bucket rules. See TESTER_CHECKLIST.md for portal UAT checks.
