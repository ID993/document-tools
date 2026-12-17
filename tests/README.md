# Document Tools regression tests

Use the .NET 10 SDK on Windows x64. Run these commands from the repository root.

```powershell
dotnet build DocumentTools.csproj
dotnet test tests/DocumentTools.Tests/DocumentTools.Tests.csproj
dotnet test tests/DocumentTools.Tests/DocumentTools.Tests.csproj --no-build --no-restore
```

The test project uses xUnit v3 with VSTest. Its runner configuration disables parallel execution. The PDFium smoke test opens a generated PDF through the Editor document factory and checks the rendered page.

To publish with the same Release settings as `publish-single-exe.bat`, use the commands below. Choose a fresh output directory when verifying publish contents.

```powershell
dotnet restore DocumentTools.csproj -r win-x64
dotnet publish DocumentTools.csproj -c Release -r win-x64 --self-contained true --no-restore -o obj/publish-verification -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:IncludeAllContentForSelfExtract=true -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
```

## Regression coverage

The DT-003 checks call the destination decision used by the Editor and, for approved exports, the real crop exporter.

| Previous check | Permanent test in `EditorOutputPathTests` | Cases |
|---|---|---:|
| An existing typed filename prompts only if it is also the actual destination | `ExistingTypedNameDoesNotPromptWhenFinalPathIsFree` | 6 |
| Decline replacement of the actual destination | `DecliningFinalPathOverwritePreservesExistingFile` | 6 |
| Approve replacement and reopen the saved PDF or image | `ApprovedOverwritePublishesReadableExportAtFinalPath` | 6 |
| Reject an attempt to save over the original | `OriginalPathIsBlockedBeforeOverwritePrompt` | 1 |
| Preserve a PDF that appears after Save As accepts a free destination | `PdfCreatedAfterDestinationSelectionIsNotOverwritten` | 1 |

| Earlier check | Permanent test |
|---|---|
| DT-002 new crop creates a readable PDF | `PdfSavingTests.CropCreatesReadablePdfAtNewDestination` |
| DT-002 unapproved replacement preserves the existing PDF | `PdfSavingTests.CropRejectsExistingDestinationWithoutApproval` |
| DT-001 and DT-002 approved replacement fails safely while locked, then succeeds after the lock is released | `PdfSavingTests.ApprovedCropPreservesLockedPdfAndSucceedsAfterUnlock` |
| DT-002 cancellation before encoding preserves existing and absent destinations | `PdfSavingTests.CancelBeforeEncodingPreservesDestination` |
| DT-001 and DT-002 generation failure preserves existing and absent destinations and removes temporary files | `PdfSavingTests.GenerationFailurePreservesDestination` |
| DT-002 abandonment before publication removes the staged file | `PdfSavingTests.DisposingUnpublishedPdfRemovesTemporaryFile` |
| DT-001 and DT-002 collision after staging preserves the destination and removes the staged file | `PdfSavingTests.DestinationCreatedAfterStagingIsNotOverwritten` |
| DT-001 and DT-002 collisions on the left, right, or both sides of a split preserve existing outputs | `PdfProcessingTests.SplitRejectsCollisionOnEitherSide` |
| DT-001 and DT-002 failure while staging the second split PDF leaves neither final output | `PdfProcessingTests.SplitDoesNotPublishLeftWhenRightCannotBeStaged` |
| DT-001 and DT-002 successful splitting produces two readable PDFs | `PdfProcessingTests.SplitCreatesTwoReadablePdfs` |
| DT-001 and DT-002 watermark and page extraction create readable PDFs and refuse to replace them | `PdfProcessingTests.WatermarkCreatesReadablePdfAndRejectsExistingOutput` |
| DT-001 watermarking refuses the original input as a destination | `PdfProcessingTests.WatermarkRejectsInputPathAsDestination` |
| DT-001 and DT-002 JPEG conversion skips existing PDFs and creates a readable PDF at a free path | `PdfProcessingTests.JpegConversionSkipsExistingPdfAndCreatesNewOutput` |

## Fixture safety

Each test creates its own directory under the system temporary directory. Test documents are generated within that directory. Tests close documents, images, streams, and file locks before cleanup. The fixture verifies the directory it owns before removing it, and save failure tests check that staging files are removed.

## Manual checks

- In Editor, press **Ctrl+S** and select PNG. In a disposable directory containing `crop.png`, enter `crop.jpg`. The prompt should name `crop.png`. Decline and check its hash, then approve and reopen the result. Repeat with only `crop.jpg` present. The export should create `crop.png` without prompting about `crop.jpg`.
- Repeat with PDF while supplying a different typed extension, and try selecting the current input as the destination. Verify the prompt names the final PDF and the original-path warning still blocks saving over the input.
- In the live dialog, check directory selection and filenames containing dots, spaces, and Unicode. The automated suite exercises the Editor decision and services without driving the native dialog.

The suite covers ordinary file failures and deliberately ordered collisions. Power loss, abrupt process termination, filesystem aliases, and behavior on network shares remain outside its verified coverage.

## PDFium synchronization

The PDFium synchronization tests hold the same process-wide monitor used by the app. A test worker signals that it is about to call a production method, and the test checks that the worker waits while the monitor is held. The monitor holder makes no native calls during that check. The tests use bounded waits and cover document and page operations, cancellation, disposal in either order, and rendered pixels that remain usable after the document closes.

Cancellation is checked before waiting for PDFium's monitor and again after entering it. A cancellation request cannot interrupt the monitor wait or a native render already in progress.

### Manual PDFium checks

- With disposable PDFs, zoom and pan while switching pages and documents. Check that the preview updates and that navigation resumes after a render finishes.
- Export a PDF crop while preview tiles are queued. Reopen a completed export and check the crop content and dimensions.
- Close Editor during a PDF preview. Check for hangs, native crashes, or managed errors. The export shutdown checks are below.

## Canvas tile worker lifecycle

The DT-008B tests run a dedicated WinForms STA message loop with a hidden canvas. A controlled scheduler and synthetic raster sources exercise the production worker and dispatch paths without opening documents or requiring user input. The tests cover cancellation before startup and while waiting for a permit, multiple retired generations, handle recreation, stale loading keys, failed and undelivered callbacks, bitmap ownership, and repeated disposal.

For manual verification, rapidly zoom and pan while switching PDF pages, documents, and image sources. Close Editor during active previews and watch for stale tiles, error dialogs, and hangs. Editor source disposal can still wait for an active preview render under its existing source lock.

### Canvas render failure recovery

A visible tile that fails rendering is attempted once per generation. Other tiles continue rendering until 96 distinct failures have been recorded. At that limit the canvas keeps drawing cached tiles and pauses new loads. **Prilagodi prikazu** retries missing tiles by starting a fresh generation while retaining valid cached tiles. Changing the source or recreating the canvas handle also starts a fresh generation.

The DT-009 tests exercise the production paint path with the STA host and a controlled scheduler. They verify continued drawing and error reporting after a neighboring tile succeeds, recovery through Fit to View, zoom levels, the failure cap with workers still running, and cancellation and stale or undelivered results.

For manual verification with a development raster source that throws for one visible tile, leave the view idle after the error, then repaint, pan, and zoom without changing tile level. Verify the failed key is not rendered again, other tiles still display, and the error remains visible when the failed tile is in view. Remove the injected fault and choose **Prilagodi prikazu**. Verify that the missing tile renders and cached tiles are reused.

### Separate canvas cache-capacity issue

When more than 96 tile keys are visible, insertion of a successfully rendered tile can evict another still-visible tile. The next paint can request the evicted tile again, creating repeated rendering even when every render succeeds. DT-009 leaves cache eviction unchanged.

## Editor export lifecycle

The DT-008 tests run Editor on a dedicated WinForms STA thread. Synthetic raster sources pause the real crop exporter so tests can exercise close requests, overlapping Save As attempts, navigation, and direct disposal. One case exits the STA message loop before releasing the export and checks that the worker completes and frees its resources.

### Manual export checks

- Start a large crop export from a disposable PDF. Try the close button and Alt+F4 while the export runs. Verify that Editor shows a wait message and remains responsive. Dismiss the completion message, reopen the output, and close Editor again. Repeat with Editor as the startup window and with Editor opened from Quick Tools.
- During export, try Ctrl+S, Open File, Open Folder, file and page navigation, folder-list interaction, and dropping another file or folder. Verify that the selected document, page, folder list, and existing processed markers stay intact. Try the same commands again after export.
- Cancel the native Save As dialog and retry. Then approve replacing a disposable PDF held open without write or delete sharing. Verify the error appears, the existing PDF is preserved, and a later export succeeds once the lock is released.

## Editor raster publication

Editor stages JPEG, PNG, and TIFF in the destination directory and publishes only after encoding and closing the temporary file. The final filename selects the encoder. Save As approval authorizes replacement at the selected path. It does not identify a particular filesystem object, so a file that takes the place of an approved destination can also be replaced. If Save As accepted a free path, a file that appears there later is preserved.

The DT-012 tests compare real exports to the prior file-based encoders and cover both extensions for JPEG and TIFF, all three JPEG quality profiles, and PNG. They also cover original-input protection, locked destinations, late collisions, partial writes, cancellation, and temporary-file cleanup. Cancellation is checked before staging and immediately before publication. It cannot interrupt synchronous encoding or a move already in progress.

For manual verification, use a disposable image and repeat Save As for JPG, JPEG, PNG, TIF, and TIFF. Decline an overwrite and verify the existing file is preserved. Approve an overwrite and verify the result opens with the expected crop and quality. Try an approved replacement while a file handle denies delete sharing, then retry after releasing the handle. Confirm that Editor reports the failure and the original destination remains readable. A forced exit can leave a temporary file behind.

## Quick Tools raster watermark publication

Quick Tools stages JPEG and PNG before publishing the usual `_watermarked` output beside the input. If that path already holds a file, Apply reports that processing was skipped. A file that appears later is preserved by the shared publisher and Quick Tools reports a collision.

The DT-012B tests use wide and tall synthetic logos with opaque, semitransparent, and transparent regions. They check Quick Tools placement, scaling, and blending, JPEG quality 80, PNG dimensions and DPI, and active Editor crop watermark rendering. They also cover existing and locked destinations, late collisions, normalized original paths, corrupt inputs and logos, and temporary-file cleanup.

For manual verification, apply Quick Tools watermarking to disposable JPG, JPEG, and PNG images. Reopen each output and check the watermark and dimensions. Run Apply again and confirm that the skip message names the output and that the input and output hashes are unchanged. Repeat with an existing output held open, and check that corrupt input or an unwritable destination reports an error without a success dialog.

The current Quick Tools renderer truncates scaled logo dimensions to whole pixels. A very small input or an extreme logo aspect ratio can reduce one dimension to zero. Verify this edge case when reviewing the replacement logo. DT-012B preserves the existing geometry.

## Rotated PDF page splitting

The DT-007 tests reopen both outputs of the real splitter and compare their PDFium renders with the displayed halves of the original. Asymmetric colored marks and a diagonal vector line detect reversed halves, incorrect clipping, and shifts. Fixtures cover quarter turns, equivalent and inherited rotations, fractional and negative box coordinates, and a CropBox extending beyond the MediaBox. Separate tests check rejected geometry, rejected rotations, and preservation of the page's drawing operators and embedded JPEG stream.

For manual verification, split disposable PDFs at 0°, 90°, 180°, and 270° from Quick Tools. Open the `_left.pdf` and `_right.pdf` files beside the source and verify the markings and readable text on each side. Repeat with an offset crop rectangle and with an existing destination to check the error and preservation of the existing file.

Page splitting is visual cropping. Content outside the visible page boundaries can remain embedded in either output, so the split files are unsuitable for secure redaction.

## TIFF render memory

The DT-010 tests cover exact pixels and DPI in stripped, tiled, and multipage TIFFs, including short final strips and oversized strip metadata. They also cover invalid sizes, cancellation, decode failure, and LZW crop exports with wide and tall synthetic logos. The allocation check warms the decoder and measures thread-local managed allocation during a 512 × 512 render of a synthetic 4096 × 4096 LZW page. It uses a 48 MiB ceiling to leave headroom for the decoder.

For manual verification, open disposable striped and tiled TIFFs, including a multipage file with different page sizes and resolutions. Zoom, navigate between pages, and close Editor during preview. Reopen the file and verify that a watermarked TIFF crop keeps the expected pixels, DPI, and LZW compression.

A genuine full-page TIFF strip still requires a full-width decode buffer. Large crop exports still hold the sampled raster, rendered bitmap, and export bitmap before encoding. The existing fixed-paper crop conversion can overflow with extreme DPI, and the visible-tile cache eviction issue described above remains open. With the pinned LibTiff decoder, a TIFF missing the rows-per-strip tag can return an empty raster even when decoding reports success. DT-010 preserves that existing behavior.
