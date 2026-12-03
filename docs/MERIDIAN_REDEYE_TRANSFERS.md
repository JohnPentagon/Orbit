# Meridian Enterprise ↔ RedEye: controlled handover UAT

## Meridian Explorer → RedEye

In the hosted .NET portal, **Connections → Meridian** uses the existing Enterprise Explorer connector. This does not automate the PowerWeb browser or read a local workstation's Windows identity.

1. Use a non-production Explorer view/filter that publishes one intended revision per document, and make sure the Explorer repository has synchronised. Configure the approved HTTPS Explorer application URL, normally `https://<approved-host>/BCEnterprise`, the view ID, internal filter name, and the Meridian property names needed by the mapping. Confirm vendor settings and authorised test access and give a non-secret evidence reference.
2. The app needs a private route and certificate trust to the host, `Orbit__AllowedApiOrigins` must list the exact origin, and Explorer must accept a service credential over HTTPS for both its API and native download. Give it only the relevant view and **Download native document** permissions. Do not expose Enterprise IIS publicly or put secrets in notes. A Windows-integrated-only deployment needs an approved on-network execution arrangement; this release does not add one.
3. Run a Meridian connection read, then open **Transfers** and select the Meridian Explorer source and test RedEye destination. Orbit loads the first 25 view/filter results and offers rows reporting native files. This is a bounded view, not a full vault list. No folder tree is inferred; use a flat bucket or one existing RedEye group.
4. Select one small disposable file, verify its published revision, and review the RedEye artefact type and bucket-specific routing. A Meridian → RedEye mapping may use Meridian document fields, including `revision` and selected `properties.<name>`, just like the comparison mapping. Do not assume a filename is the document number.
5. Prepare a preview and confirm that it creates nothing remotely. When ready to test, use the existing `Orbit__EnableFileTransfers=true` switch and explicitly confirm the copy. Orbit revalidates the saved view and revision immediately before copying, fetches `DownloadUrlSource`, and reuses the existing multipart upload, duplicate checks, checksums, group handling and read-back. It never uses the PDF rendition in place of the original.
6. Verify that RedEye received the correct native file, number/title, revision effect, workflow, group and metadata. Check that Meridian is unchanged. If RedEye says the result is uncertain, inspect Transfer history and use the existing reconciliation flow rather than resending it.

Only the documented Explorer native download URL shape is currently supported: same HTTPS origin as the approved connection, standard `/bcenterpriseex/download` path, saved view, and a revision-specific `CT=RevisionContent` query. HTTP links, other hosts/paths, redirects, partial bodies and sign-in pages stop before the RedEye POST. Request a sanitised URL shape and version-matched contract if the customer uses a different supported deployment. No URL, credential or source bytes are stored in the transfer record. The same 20 MiB per-file limit and up to ten selected items apply.

## RedEye → Meridian Enterprise: manual import handover

In **Transfers → RedEye → Meridian handover**, choose the RedEye connection, provide a single artefact ID and its original PDF or DWG filename, review the checksum and download the ZIP. It contains the latest approved native file supplied by RedEye plus a JSON manifest. It is **not** a Meridian Import Package or a Meridian upload. Review the provenance, put a disposable file into a review folder through PowerWeb, and apply the customer's approved document type, metadata, and revision procedure. For bulk Import Packages, obtain the Meridian administrator's versioned profile and metadata workbook template; the JSON is not a replacement for either.

The Explorer Web API cannot write into Meridian. An automated reverse path needs the supported interface for that deployment: an approved and version-matched vault-side integration for Enterprise, or the entitled Cloud Project Exchange API when the destination is a Cloud project document. Do not use a browser session as an undocumented API, or replace/release a master by default.

## Official references

- [Meridian Explorer GetDocuments, including native and rendition URLs](https://help.meridian360.com/2024/Content/Online_Help/Enterprise_Server/Explorer/WebAPI/GetDocuments.htm)
- [Meridian Explorer native download permissions](https://help.accruent.com/meridian/Content/Online_Help/Explorer/Documents/DownloadFiles_Explorer.htm)
- [RedEye artefact upload](https://api.redeyedms.com/#upload) and [latest approved native download](https://api.redeyedms.com/#downloadnativefile)
- [Meridian Import with Packages](https://help.accruent.com/meridian/Content/Online_Help/Enterprise_Server/Packages/ImportPackage_CheckList.htm)
- [Meridian Cloud API overview](https://help.accruent.com/meridian/Content/Online_Help/Cloud_Portal/Integrations/MeridianCloudAPI.htm)
