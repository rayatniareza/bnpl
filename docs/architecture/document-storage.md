# Private KYC Document Storage

Use only synthetic JPEG and PNG images for development. Do not upload real identity documents.

## Storage and versions

Customers owns `IDocumentStorage` and its PostgreSQL adapter. `customers.documents` holds business metadata. `customers.document_objects` holds a random UUID and the original validated bytes in a separate `bytea` column. Normal profile, application and document-list queries do not fetch image bytes. No persistent filesystem directory, static route, public URL or client-chosen key is used.

`StageAsync` validates an upload, runs registered scanners and stages a new object in the scoped `CustomersDbContext`. It returns an internal key, detected MIME type, byte count and lowercase SHA-256 digest of the original bytes. The digest is an integrity reference, not a credential or permission. The caller adds the version metadata and saves both in the same context and transaction. A rollback discards both, without a filesystem cleanup job. Do not save unrelated changes after abandoning a staged upload.

Replacement generates a new object key and metadata version rather than overwriting old evidence. A subsequent application can carry forward an existing object. A restricted foreign key prevents deleting an object still used by any version. The storage port has no overwrite or delete operation.

## Upload checks

- Configure `Documents:MaxBytes` (`Documents__MaxBytes` in the environment). The default is 5,242,880 bytes per file. Values outside 1 through 20,971,520 fail closed. Keep host and reverse-proxy body limits consistent, allowing for multipart overhead. The adapter counts actual stream bytes and reads at most one byte over the limit.
- Reject empty or unsafe filenames, traversal, control characters, directory separators and drive prefixes. Never use a filename as a path or persist it. Accept `.jpg` or `.jpeg` with `image/jpeg`, and `.png` with `image/png`, case-insensitively.
- Check the file signature and terminal marker against the declared type. SkiaSharp must detect the same format. Check dimensions before allocating the pixel buffer: at most 6,000 per axis and 16,000,000 pixels total. Reject multiple frames and require a successful full decode, not just a readable header.
- Validation failures use `document.too_large`, `document.invalid_file_name`, `document.unsupported_type` or `document.invalid_image`. No failed validation stages a database object.
- `IDocumentScanner` is an extension point, not an installed antivirus product. A negative scanner result rejects the upload and scanner exceptions abort staging. No scanner is registered by default. Decoding does not sanitize embedded metadata or guarantee malware-free content.

## Access and operations

Authorize by document ID before resolving the internal storage key. Customer access must verify ownership; backoffice viewing requires `customers.documents.read` and an admin session. Never accept a raw storage key from a client. Return the detected image type with private no-store and no-sniff protections. Audit access by document ID, not content, filename or storage key. Do not log upload bodies or document response bytes.

Database backups, replicas and transaction logs contain the same sensitive originals, potentially including EXIF. Restrict access, protect transport and storage, define retention and recovery, and provision a scanner before accepting real data. Monitor database growth and memory under concurrent decoding. Moving to a separate private object store would require a new adapter and explicit staging, recovery and orphan reconciliation; an external write cannot rely on the current database rollback.

`backend/tests/RY.UnitTests/StorageTests.cs` uses synthetic images to cover supported formats, signatures, traversal, dimensions, truncation, configured limits, scanner failure and version-specific keys.
