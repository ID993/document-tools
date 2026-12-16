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
