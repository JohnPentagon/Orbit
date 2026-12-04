v0.23.0 adds per-connection bucket upload-rule profiles in File transfers. Use the supplied FlagFromMeridian template for the reviewed script. See [configuration and verification](REDEYE_BUCKET_PROFILES.md). Existing settings/data are retained; no new resources or migration.

v0.22.3 marks mapping profiles from another saved source scope as unavailable in Transfers and explains the remedy before preview. The backend still enforces the same exact source-scope check; it never silently applies rules to a changed selection. Connection-pair/deleted-profile failures now have a separate message. No new settings or data migration.

> v0.22.2: [RedEye upload/staging review](REDEYE_UPLOAD_REVIEW.md) verifies the documented transport and adds inline recovery controls. No staging folder or setting change is required; live bucket acceptance remains pending.

# File transfers — v0.21.0 UAT

## Implemented direction

**Autodesk/ACC original files → RedEye artefacts**, through the hosted native .NET portal's Transfers page. Originals remain in Autodesk. This is a file copy with optional mapped metadata, not a move or scheduled synchronisation. Other directions, uploading to Autodesk/Meridian, nested destination folder creation and large background jobs are not enabled in this release.

### Enable only when ready to copy

Deploy the v0.21.0 Windows x86 ZIP through the existing Kudu process. In **Azure Portal → OrbitPortal → Settings → Environment variables → App settings → Add**, enter:

- Name: `Orbit__EnableFileTransfers`
- Value: `true`

Apply the setting and restart. Keep existing Entra, encryption, data and key-ring settings. No new Azure resource, queue, database or service plan is needed. The setting defaults to false: source browsing and previews work before it is enabled. Set it false again to stop new copy/recheck operations. It is separate from `Orbit__EnableRedEyeWrites`; that metadata-edit flag is not changed or required by the transfer module.

Actual vendor API calls and file traffic remain subject to your existing Autodesk, RedEye and Azure agreements/quotas; no live file copy was performed during development.

## Test from the portal

1. Configure and test your existing Autodesk and RedEye connections. For Autodesk, save the intended folder, recursive scope or individual-file selection on Connections first.
2. Open **Transfers**, choose the source and **Load source files**. Select a small test file. UAT batches support **1–10 files, at most 20 MB per file**. File-name/path filtering locates files beyond the first 500 matching preview entries.
3. Choose the RedEye destination and **Load destination options**. The key uses its saved, confirmed API header and prefix. Read access alone does not prove upload or group-assignment permissions.
4. Optionally select a saved mapping profile for this exact source/target pair and unchanged source scope. The transfer reuses parameter/value transformations and required-value/bSDD rules. Matching keys identify documents for comparisons; this copy operation does not use them to select an overwrite target.
5. Choose **Validate mapped values before copying**, or explicitly **Skip quality validation and copy**. Validation findings block affected files. Skipping does not bypass permissions, version/size guards, vendor requirements or the confirmation step. If no profile is selected there are no mapped-value quality rules to check.
6. Choose the artefact type: document, drawing or media. Choose whether matching content hashes should skip a file or stop it for review.
7. Select destination handling:
   - **Flat destination / one existing group:** use the bucket rules, optionally adding a selected group.
   - **Preserve relative path in metadata:** specify a metadata key supported by the bucket rules. Each file receives its own original relative path; this preserves location information, not a physical directory tree.
   - **Map source folders to existing groups:** choose a destination group for each selected source parent folder. RedEye groups are associations, not nested directories; no groups are created.
8. Add any constant upload-rule keys needed by the bucket, then confirm those rules with the RedEye administrator. Names from `metadata.<name>` mappings become upload metadata key names; other names are passed as the rule keys shown in the preview. ORBIT does not invent a universal title/document-number/workflow routing key.
9. **Prepare transfer preview.** Review every file's version-derived filename, path, metadata, group and validation finding. Preparation sends no uploads. The preview binds connection generations, profile/reference versions, destination key/group inventory and the source version/storage identity. It expires after 30 minutes.
10. Confirm the reviewed batch and select **Confirm and copy ready files**. Keep the page open. Files run sequentially, with status recorded per item. Reloading does not silently resume a batch.

## RedEye revision and duplicate behaviour

The documented upload API delegates routing and revision decisions to the bucket upload rules. **An upload may create a new artefact or a revision of an existing artefact.** Confirm those rules on an approved test bucket before copying. This release cannot guarantee create-only behaviour or force a vendor-specific revision policy.

ORBIT checks SHA-256/MD5 content hashes through the documented duplicate endpoint and keeps a durable SHA-256 receipt per destination connection. A matching hash is handled using the selected skip/stop policy. This does not prevent a different file with the same document number from becoming a revision under the bucket rules. There is no automatic overwrite or destructive-delete API call issued by ORBIT itself; the upload's vendor-side revision effects are governed by the confirmed rules.

## Verification, retries and history

- Source version/metadata and permissions are rechecked before the copy. A source change needs a new preview. The operation copies the pinned original, not a preview rendition.
- Signed storage links come only from the vendor endpoints. Only supported signed S3, Azure Blob or Google Cloud Storage HTTPS hosts are accepted. API credentials are never sent to storage URLs; redirects are not followed. Other storage/auth contracts stop for review.
- Before upload, the content-hash reservation and in-progress row are saved atomically. There is no automatic HTTP upload retry. A repeated request for a verified item returns its recorded result without uploading again.
- The returned artefact's bytes are checked before changing groups. Final verification compares SHA-256, reviewed metadata and required group membership. Upload-rule-only keys that are consumed for routing but not retained as metadata will produce **Uploaded — review required**; the upload is not repeated. This is deliberate visibility, not a failed-file retry.
- A pre-upload failure records **Not uploaded — retry available**. Review and explicitly retry the ready/failed batch; completed/skipped items are omitted.
- A timeout, lost/malformed upload result or verification problem records **Outcome uncertain** or **Uploaded — review required** and pauses the batch. Do not prepare another copy to work around that state.
- Use **Transfer history → Destination artefact ID → Recheck destination — no upload**. For an unknown outcome, identify the artefact in RedEye first. Recheck verifies its bytes before optionally retrying the reviewed group assignment and read-back. It never sends the file a second time. Reconciliation can outlive the source preview expiry/profile change, but a destination connection-generation change requires administrator review; it does not silently use different destination credentials.
- RedEye detail/native-download reads may expose an approved revision rather than an unapproved new upload. If workflow approval or asynchronous processing is pending despite `async=false`, read-back may need a later explicit recheck. ORBIT does not advance approvals automatically. Unknown outcomes are not described as verified copies.

Owners with both connection and run permissions prepare/execute/recheck; other project roles can view the history. Server-side project grants, CSRF and current roles are enforced, including role changes during a transfer. The current single-instance UAT hosting model is retained. Per-file work has a 180-second deadline, with bounded HTTP reads; larger/resumable transfers remain future work.

History retains the reviewed metadata, outcomes, source version identity and content hash, not binary file contents, credentials or signed URLs. File bytes are buffered briefly in memory. The latest 50 batches are shown. Existing audit events record the acting user and transfer state without embedding file metadata values.

## Official contracts used

Reviewed 24 November 2026:

- [RedEye upload](https://api.redeyedms.com/#upload): `POST /api/v2/upload?async=false`, multipart `file` and JSON `data`; `InputUploadRequest` includes artefact type, metadata and hashes.
- [RedEye duplicate hashes](https://api.redeyedms.com/#checkfilesexist): `POST /api/v2/files/exist`.
- [RedEye group association](https://api.redeyedms.com/#addgroupstoartefacts): `POST /api/v1/artefact-groups`.
- [RedEye native download link](https://api.redeyedms.com/#downloadnativefile): `GET /api/v1/artefacts/{id}/download`; artefact detail is read back separately.
- [APS item detail](https://aps.autodesk.com/en/docs/data/v2/reference/http/projects-project_id-items-item_id-GET/) and [version detail](https://aps.autodesk.com/en/docs/data/v2/reference/http/projects-project_id-versions-version_id-GET/): current tip and storage object.
- [APS signed S3 download](https://aps.autodesk.com/en/docs/data/v2/reference/http/buckets-:bucketKey-objects-:objectKey-signeds3download-GET/): complete original download.

The RedEye generated examples use localhost and omit effective authentication detail; ORBIT uses your configured, previously confirmed production API origin/header, not those example hosts. Vendor contracts have been exercised with simulated HTTP responses; live tenant upload rules, download permissions and end-to-end transfers remain customer acceptance work.

## Customer checklist

- [ ] Deploy and confirm `/api/health` shows `0.21.0`.
- [ ] Prepare a one-file preview with execution disabled; confirm no destination artefact appears.
- [ ] Confirm test-bucket upload rules, metadata/routing keys, revision behaviour and API-key write/group permissions.
- [ ] Enable `Orbit__EnableFileTransfers=true`; copy one disposable original and inspect it in RedEye.
- [ ] Compare bytes/hash, metadata, group membership, revision action and retained source file.
- [ ] Test required/bSDD validation and the explicit skip-validation mode.
- [ ] Test path metadata and two source folders mapped to existing groups.
- [ ] Repeat the same batch/item and a matching-content preview; confirm no duplicate upload.
- [ ] Test a read-back/group failure and use destination recheck without uploading again.
- [ ] Test a changed source version, expired preview, viewer account and another project.
- [ ] Confirm audit/history persistence after an app restart and the narrow-screen layout.

Automated tests cover the three destination modes, multipart bytes and metadata, duplicate receipts/hashes, lost upload responses, group-only recovery, content mismatch before group changes, stale versions/configuration, preview/digest confirmation, CSRF/project/viewer boundaries, role revocation and concurrent requests. The browser fixture covers selection, mapping/quality options, group routing, disabled execution, confirmation, uncertain pause/recheck, persisted history, project switching and mobile layout. No live vendor credentials or customer files were used.

## v0.21.1 — interrupted/empty response fix (1 December 2026)

The portal previously called `Response.json()` unconditionally. An empty server/gateway response could therefore show “Unexpected end of JSON input” instead of the HTTP status and transfer outcome. That message alone does not prove whether an upload was sent.

The patch handles empty/non-JSON responses, reloads recorded history after an interrupted execute/recheck, clears copy confirmation and never retries automatically. If history cannot be loaded, the actionable stale preview and history are removed until an explicit refresh succeeds. Active requests remain blocked from another copy. Unresolved latest batches open automatically and file statuses are also shown in the batch summary.

Unexpected server errors now return structured diagnostics. File-level failures retain their phase and reference while distinguishing a known pre-upload failure from an uncertain/post-upload outcome. Diagnostic logs include exception type, phase and request reference, without raw exception text, credentials, signed URLs or vendor response bodies.

For the reported live failure, the underlying vendor/server cause remains unconfirmed. Deploy v0.21.1, keep existing settings/data, open Transfers and select Refresh history. Inspect the existing batch before preparing another copy. If still blocked, report the visible status, “Stopped at” phase and reference only; no keys or document metadata are needed.

Additional automated checks cover empty HTTP 500/200 responses, HTML gateway errors, connection loss, active requests, unavailable history, unexpected exceptions before/after upload and absence of automatic upload retries. Customer live verification is pending.

## v0.21.2 — optional RedEye duplicate-result list (1 December 2026)

Customer UAT confirmed both selected files stopped at **destination duplicate check**, before any upload, with “RedEye duplicate-check response is unsupported.” No terminal or direct vendor-response access is required to continue testing.

The published `FileHashesResp.items` property is optional. The previous parser incorrectly required an array at that property even for an empty result. The compatibility parser now accepts an empty object, an absent/null list in an otherwise empty `items` envelope, a typed `items` hash list (case-insensitive field name), or a direct typed hash array. Every returned hash must match one of the requested SHA-256/MD5 hashes; hash letter case is normalised for comparison. Error envelopes, unknown wrappers, booleans, malformed lists and unexpected hashes still stop before upload. Duplicate prevention is not bypassed.

If the live response has another shape, the portal now reports only its structure, for example `object{data=array(0)}`. No raw payload, error text, hash values or credentials are echoed. This lets the next compatibility issue be diagnosed entirely from the portal.

The exact live payload was not accessible during development; the supported variants were tested with simulated vendor responses. Deploy v0.21.2, preserve all settings/data, refresh the page and retry the existing **Not uploaded** items through Review this batch. If the preview expired, load the source files and prepare a new preview. Inspect the new outcome before further retries.

- [ ] Customer: repeat a previously blocked nonduplicate test file and verify the destination upload/read-back.
- [ ] Customer: copy identical content again and confirm the duplicate policy skips/stops it without uploading.
- [ ] If still blocked: report the visible response shape and phase; no terminal or API key is needed.

## v0.22.0 — add-in routing conventions and fresh-preview recovery

The supplied Revit upload example confirms a useful bucket-specific convention: `TARGET_GROUP` contains the group **name**, `WORKFLOW` the workflow rule value, and `DRAWING_NUM` / `DRAWING_TITLE` the document identity values. It uses the same multipart `file` + JSON `data` endpoint. This is reference evidence, not independent live verification of all buckets. No credential or customer-specific group/workflow default from the example is embedded in ORBIT.

### Expired previews

The supplied screenshot's 409 occurred at the preview-expiry/connection-generation guard, before another duplicate check or upload. Messages shown on the file rows were retained from the earlier attempt. Refreshing history does not renew an old preview.

The portal now marks expired previews, disables copying them and offers **Reload files for fresh preview**. This performs source/destination reads, reselects still-available unuploaded file IDs, restores the connection pair, profile, artefact type, quality mode, group choices and saved workflow where available. It clears confirmation and additional constant/path keys: review/re-enter those values and confirm the upload rules before preparing a new preview. It never copies during reload and does not silently reuse completed/skipped items. Uncertain or in-progress uploads must be reconciled first. Earlier batches and their errors stay in history.

For a changed connection, use the same reload action. A profile whose source scope changed still requires deliberate editing/parameter refresh; the transfer does not retarget it automatically.

### Routing controls

- Select a destination group from the existing group list. **Send TARGET_GROUP routing key** submits its name with the upload, as in the example, as well as retaining the explicit group association/read-back step.
- Enter the exact optional **RedEye workflow** value confirmed for the bucket. Previously used names for the selected connection appear as suggestions. This is not an invented workflow-catalogue API or a claim to list every workflow.
- **Use DRAWING_NUM / DRAWING_TITLE** explicitly translates profile mappings to core `number`/`title` into those upload-rule keys. Use a profile to generate different values per file; additional constant keys apply to every selected file. The checkbox can be disabled for buckets using different rules.
- All emitted keys/values appear in the reviewed payload. Conflicting mapped/constant/selector keys are rejected instead of silently overwritten.
- Routing keys are consumed as routing inputs, not assumed to persist as metadata. Selected group membership, workflow name and document number/title are checked on the resulting artefact. Other metadata and file hashes are still verified. A mismatch remains Uploaded — review required; it does not trigger another upload.
- PDF originals use `application/pdf`; DWG/DXF use their specific media types. The payload includes top-level `fileHash` and separately computed SHA-256 and MD5 hashes. The add-in sample placed its SHA-256 value in the MD5 property; ORBIT does not reproduce that error.

No setting changes or new Azure resources are required. Existing transfer execution controls remain in force. The optional duplicate-response compatibility fix from v0.21.2 remains included. Live customer copy acceptance is still pending.

Customer checks:

- [ ] Reload an expired Not uploaded batch and prepare a new preview; confirm no upload happens until confirmation.
- [ ] Choose the correct group and exact WORKFLOW value used by the approved bucket rules.
- [ ] Review per-file DRAWING_NUM / DRAWING_TITLE mappings, or use one disposable file with the appropriate constants.
- [ ] Copy one test PDF and confirm group, workflow, identity, metadata and bytes in RedEye.
- [ ] Repeat for DWG when available and check its artefact type/media handling.
- [ ] Confirm mismatched workflow/identity remains visible for review and never causes an automatic reupload.

## v0.22.1 — HTTP 400 explanations and prior-attempt recovery

Customer UAT reached RedEye upload and received HTTP 400. Another file was blocked by an earlier unresolved receipt, and the batch stopped before a later ready file. HTTP 400 indicates a rejected request; it does not establish which routing/value was invalid or prove that the vendor made no partial change.

ORBIT now reads bounded JSON `title`, `error` and `message` fields from the vendor error response and displays the explanation with the HTTP status and phase. The active API key, Bearer credentials and URLs are removed, and raw error bodies are not logged. Error text may still describe project field values; it remains project-scoped data. If RedEye supplies no supported JSON detail, the portal says so instead of inventing a cause.

### Existing blocked attempts

- **Blocked by earlier attempt** is now distinct from a retryable download failure. **Open earlier blocking attempt** locates the receipt-owning batch, including legacy rows and older batches outside the latest 50, without sending another upload.
- If an artefact/revision exists, use its ID with **Recheck destination — no upload**. This verifies bytes before any reviewed group operation.
- Only a recorded **HTTP 400 at RedEye upload, with no returned artefact ID**, can use the absence-review action. Check the bucket, document number and revision history in RedEye first. Do not confirm absence while processing may still be pending or if any artefact/revision was created.
- After the owner confirms that check, ORBIT rechecks content hashes. Any matching hash stops release. An unchanged destination connection, current owner permissions, inactive batch and exact receipt ownership are required. This action uploads nothing.
- A successful review marks the old row **Rejection reviewed — prepare fresh preview**, records the acting user, and releases only its owned reservation. Correct the validation/routing issue, reload the files and prepare a fresh preview. The old preview itself cannot be executed again. The next reviewed attempt must claim the receipt atomically under its own ID.
- Timeouts, lost responses, HTTP 403/500 and responses identifying an artefact cannot use this action. They remain subject to destination reconciliation. There is no general “ignore unresolved upload” switch.

Unticking TARGET_GROUP or DRAWING_NUM/TITLE routing changes the payload. It does not make those keys optional for a bucket whose upload rules require them. Use the exact convention confirmed by the working utility/admin, and inspect the new vendor validation message before changing values. The source files remain untouched.

Customer acceptance:

- [ ] Deploy v0.22.1 and inspect the vendor validation explanation on the next reviewed test.
- [ ] For an earlier blocker, open its owning attempt rather than creating repeated replacement batches.
- [ ] Check RedEye for any created artefact/revision; reconcile it if present.
- [ ] Only for an eligible HTTP 400 with confirmed absence, review/release the rejection, correct the payload and prepare a fresh one-file preview.
- [ ] Confirm resolution itself sends no file and that a matching remote hash prevents release.

Automated tests simulate a RedEye rejection; they do not identify the actual missing/invalid field in the live bucket. Live payload correction and successful upload remain pending.

In this UAT exchange, the owner confirmed that **Use DRAWING_NUM / DRAWING_TITLE** had been unticked while TARGET_GROUP remained checked. That disables alias translation for core number/title mappings; it does not remove explicit canonical keys supplied separately. The preview must be inspected for actual keys/values. Re-enable the convention when using the supplied add-in's bucket rules, and supply a mapping or single-file constants; ticking the option alone does not generate identity values. The actual HTTP 400 field-level cause still requires RedEye's validation detail.
