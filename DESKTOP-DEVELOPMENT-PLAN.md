# MD File Editor Desktop Development Plan

Status: The Step 5 release candidate is built for local review. Before public distribution, resolve the reported file access, permissions, and refresh issues in S6 and complete the [remaining manual checks](desktop/README.md#manual-checks-before-public-distribution). The CodeMirror 6 migration is a separate follow-up after S6.

## Release target

Distribute one Windows 11 x64 executable named `MDFileEditor.exe`. Users copy it to any folder and run it. It requires the installed [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and Evergreen WebView2. Do not bundle either runtime or an installer. Its core editor functions work offline, and desktop settings and session data live under the user's local app data.

Users can select several Markdown files in Explorer and drop them onto the executable. They can also place a shortcut in `shell:sendto` and choose **Send to > MD File Editor**. Both routes import the selection into one editor window. The optional shortcut is created by the user. The release requires one delivered file and uses Windows' built-in Send to integration.

Maintain two deliverables from the same editor source: one `markdown-renderer.html` for posting on a static HTTPS site and one `MDFileEditor.exe` for Windows. The same HTML and JavaScript remain the shared editor UI. Public release, signing, automatic updates, and a custom Explorer **App extensions** entry are outside this build.

## Step 1. Prove single-file packaging

**Story S1.** As a Windows user, I can copy one executable to a directory and launch it under my normal account.

**Technical approach.** Use a minimal C# WPF host under `desktop/`, targeting `net10.0-windows` and `win-x64`. Publish a framework-dependent single file and bundle the needed WebView2 SDK assemblies and loader. Keep debug symbols outside the deliverable and store the WebView2 profile under `%LOCALAPPDATA%\MDFileEditor`. Use .NET's standard missing-runtime message and show a clear message if Evergreen is missing. See [single-file publishing](https://learn.microsoft.com/en-us/dotnet/core/deploying/single-file/) and [WebView2 distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution).

**Acceptance.** Copy only `MDFileEditor.exe` to a fresh folder with spaces in its path. Confirm it renders the test page offline with the prerequisites installed and needs no adjacent files. Check the messages for missing .NET and WebView2.

**License check.** Verify that no .NET, WPF, or Evergreen runtime binaries are bundled. Keep the app, .NET launcher, and WebView2 SDK notices in the offline **Licenses** view.

**Depends on** the installed .NET SDK, package restore access, and Evergreen WebView2 on the test machine. **Review gate** is the runnable packaging proof. Bring any required packaging or prerequisite changes back for review.

**Result.** The 1.2 MiB proof rendered offline using the installed runtimes. Step 2 uses the same framework-dependent packaging.

## Step 2. Run the shared editor offline

**Story S2.** As a desktop user, I can launch the editor, read and edit Markdown offline, and retain my settings between launches.

**Technical approach.** Generate embedded desktop assets from the existing `markdown-renderer.html` using recorded dependency versions and integrity checks. Include editor libraries, styles, and bundled licensed fonts or documented system font fallbacks. Keep the source HTML as the common entry point. Serve a fixed list of embedded resources at a stable local HTTPS origin using WebView2's resource request API, with no listening server. Missing routes on that origin fail locally. See [local content in WebView2](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/working-with-local-content).

**Story S2a.** As a user opening a Markdown file from someone else, I can read it without giving it access to the app's local file permissions.

**Technical approach.** Replace the shared hand-written HTML filter with a maintained sanitizer such as DOMPurify, pinned and bundled for desktop. Restrict document output to safe HTML and URLs, and prevent document elements from colliding with app controls or fragment IDs. Render file and folder labels as text using DOM APIs. Keep app behavior in trusted event listeners. Serve the trusted inline script as a generated embedded script asset in the desktop build, or pin its CSP hash, so the desktop content security policy can exclude arbitrary inline JavaScript and event handlers. Block remote subresources, keep navigation inside the local app origin, suppress untrusted frames and new windows, and open supported user-clicked links in the default browser. Keep host objects disabled and web messaging off until the reviewed import and window lifecycle contracts need it. The desktop app blocks automatic requests for remote document images. Opening exported HTML separately may still require network access for its styles or images. See [OWASP sanitization guidance](https://cheatsheetseries.owasp.org/cheatsheets/Cross_Site_Scripting_Prevention_Cheat_Sheet.html) and [WebView2 security guidance](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/security).

**Early compatibility check.** On the packaged host and its final local origin, use disposable files to verify that host-created WebView2 handles can be delivered to the page, read, written with the intended permission, and stored and retrieved in IndexedDB. Check usable permissions separately after restarting. Check the installed runtime and minimum supported runtime behavior, native browser pickers, and availability of drop handles. This is a bounded test of the file API before S4, with no permanent launch integration. If handle delivery is unavailable, stop for review before introducing another file-access design. If a restored handle requires access again, offer a user-initiated regrant or reselect flow.

**Acceptance.** From a copied executable, launch offline and render headings, tables, highlighted code, and in-document links. Exercise Edit and Split View, verify preferences after restart, and smoke-test the browser edition. Confirm untrusted Markdown cannot run scripts, impersonate app controls, trigger automatic external requests, or gain additional file access through the host. Verify the file API check and the release dependencies and license inventory below. Scope the offline claim to editor assets and local workflows.

**Licensing gate.** Verify permission and collect exact upstream texts before vendoring any asset. Include the web dependencies in the same offline **Licenses** view, preserve attribution during minification and embedding, and check separately any assets copied into the browser distribution or exported HTML.

**Depends on S1.** Review the offline editor and publishing process before integrating new file workflows.

**Result.** See the [offline build and verification notes](desktop/README.md). The installed runtime delivered scoped handles and restored them from IndexedDB. After restart the permission returned to `prompt`; S3/S4 must preserve the user's work and support regranting access. Check actual picker and drop workflows with the S3 tests.

## Step 3. Fix multi-file drag-and-drop in the editor

**Story S3.** As a browser or desktop user, I can drop several Markdown files into an accepted drop region and find all of them in the sidebar, with my active document and edits preserved.

**Technical approach.** In the shared HTML drop handler, invoke `getAsFileSystemHandle()` for every eligible item synchronously before the first `await`. Resolve results independently so a missing or rejected handle does not abort the batch. Use a single handle-identity rule across drop, picker, and sidebar activation. Match files listed in loaded directories as well as individual files. Reactivate a hidden row on explicit reimport and keep distinct files with the same name. Preserve folder handling and the current drop regions. Use a shared serialized batch importer, with one sidebar update and session write per batch where practical. Separate sidebar import from opening a document. Auto-open the first readable file only if the editor is still empty at the point of activation. Use an explicit active-document check that covers empty files and pasted content, and reject outdated asynchronous loads when the user has since opened another document. Check picker and drop capability independently. Use a handle-based Open command in the desktop build so users can save back to files they open there. Keep the in-memory browser fallback where handles are unavailable and make its save and session limits clear. See [MDN's drop timing guidance](https://developer.mozilla.org/en-US/docs/Web/API/DataTransferItem/getAsFileSystemHandle#examples).

**Story S3a.** As a user switching files or reopening the editor, I can trust that Save and Auto Save apply to the intended document and that the restored sidebar matches the saved session.

**Technical approach.** Use one active-document lifecycle for open, refresh, restore, and unload. Keep working text and the last successfully read or written text separate. Cancel or bind delayed work to its originating document, capture document identity and contents for each write, serialize saves for that document, and ignore stale UI updates when a save completes after a switch. Update the clean baseline only after the write succeeds. Before unloading or replacing a dirty document, finish a permitted save or request explicit discard. Keep permission messages out of document text, preserve dirty edits when access fails, and require an explicit action to regrant access. Keep existing IndexedDB data readable. Persist directory ownership with the active file, with a fallback for older records, so a file under a restored directory can be found before its collapsed contents are listed. Await IndexedDB transaction completion, handle read/write failures, and make startup settle into either restored or degraded state for subsequent imports. See [IndexedDB transaction completion](https://developer.mozilla.org/en-US/docs/Web/API/IDBTransaction/complete_event).

**Story S3b (must have).** As a user editing a file in more than one app, I can use Save or Auto Save without silently overwriting changes made by another editor.

**Technical approach.** Record a fingerprint of the disk bytes from the successful read or write that established the document baseline. In the serialized save path, after checking permissions and immediately before opening the writable stream, read a fresh snapshot of the intended file and compare its contents against that baseline. Timestamps and file size alone are insufficient. If bytes differ or the destination cannot be revalidated, stop the write, preserve the dirty draft, and show a conflict or access error. Pause Auto Save for that document until the user resolves the conflict. Reload requires explicit confirmation before discarding the draft. This is a pre-write check, with a remaining race if another process changes the file after the check.

**Conflict acceptance.** Change a disposable file in another editor while it has unsaved changes in MD File Editor. Verify separately that Save and Auto Save preserve both versions and show the conflict. Include a same-size edit, a missing or unreadable target, and an unchanged file that saves normally. Confirm later Auto Save attempts do not overwrite the conflicting disk version.

**Acceptance.** Drop batches in Chromium and desktop. Cover an empty editor, an open zero-byte file, and an unsaved document. Verify duplicates across sidebar groups, equal filenames in different folders, directories, an unavailable item, and rejected drops outside allowed regions. Check browser fallback separately. Exercise a delayed save during file switching, a failed save, edit-to-view transitions, dirty unload, and restore of both a standalone file and a directory file. Verify existing session records still load and an IndexedDB failure completes startup with a visible status.

**Depends on S2 for hardened rendering and desktop verification.** The browser drop fix itself can be developed independently. In the approved sequence it enters at Step 3. Review the active-document behavior and shared batch import contract before S4.

**Result.** Packaged WebView2 tests covered drop-event timing, handle rejection, duplicate names, dirty and zero-byte documents, same-size external edits, missing files, delayed saves, stale file reads, and session restart. The native picker opened; full selection and save-back, and a physical Explorer drop into the editor, were not verified in this step.

## Step 4. Receive batches from File Explorer

**Story S4.** As a Windows user, I can select multiple Markdown files and drop them onto the executable or use **Send to > MD File Editor**. They appear in one editor window, and work already open stays intact.

**Technical approach.** Read Explorer arguments as individual paths. Accept existing user-selected Markdown files by validated absolute path, retain input order within a batch, and report skipped entries together. Use a mutex and a current-user-only named pipe scoped to the interactive Windows session. Use a small, bounded protocol for file batches, with startup retry and a visible timeout or forwarding error. Acknowledge ownership when the primary instance accepts a batch into its queue. Wait for the trusted page's readiness signal and process batches in order. Track batch IDs and outcomes so retries or a reload do not silently drop or double-apply a selection. Bring the existing window forward when Windows allows it. See [current-user named-pipe scoping](https://learn.microsoft.com/en-us/dotnet/api/system.io.pipes.pipeoptions).

Use the WebView2 host's file-handle API to pass only the selected files to the trusted top-level editor page. Check the sender and target against the exact app page, validate message types and fields, and route handles through the S3 importer. Grant only the access needed for the user's selection and keep the renderer from requesting arbitrary native paths. A restored document counts as already open. Keep that document's content, selection, and reading position. Use the same narrow lifecycle channel to guard normal window close when there are unsaved changes. Let any pending write finish or offer explicit save, discard, or cancel, and keep the window open on save failure unless the user explicitly discards. See [WebView2 file-handle APIs](https://learn.microsoft.com/en-us/dotnet/api/microsoft.web.webview2.core.corewebview2environment) and [how Send to launches a shortcut](https://devblogs.microsoft.com/oldnewthing/20170403-00/?p=95885).

**Acceptance.** Exercise both actual Explorer routes on Windows with one and multiple files, paths containing spaces and Unicode, and same-named files in different folders. Verify cold launch with and without a saved session, warm launch with unsaved edits, rapid successive launches, retries, and a batch containing an unavailable file. Confirm one window, one sidebar row per distinct file, and the same active document. Check close with Auto Save off, with a save in flight, and with a save failure. Record practical batch limits observed for the Explorer routes.

**Depends on S1 for the executable, S2 for trusted origin and session startup, and S3 for the batch import contract.** Review an end-to-end Windows demonstration before release verification.

**Result.** The packaged app passed startup and rapid forwarding, path identity, restored-session, save-back, and dirty-close checks. Windows Shell drop handlers delivered multi-file selections through both the EXE and a shortcut. The Explorer pointer/menu demonstration and practical long-selection limits remain manual checks. See [shortcut setup and verification notes](desktop/README.md).

## Step 5. Verify the release and prepare handoff

**Story S5.** As a user receiving the release, I can run one executable, set up the optional Explorer shortcut, and use the desktop build for my existing Markdown workflow.

**Technical approach.** Copy the final executable into a fresh folder and launch it offline on Windows 11 x64 with the two prerequisites installed. Use disposable Markdown fixtures to verify Save and Auto Save target the correct file and stop on external changes, folder access and sidebar restoration work after restart, and revoked or missing access fails visibly. Check Split View, clipboard, HTML export, and printing in the packaged host. Review bundled components, advisories, and notices. Document the build command, prerequisites, and optional shortcut in `shell:sendto`.

**Acceptance.** Deliver `MDFileEditor.exe`, reproducible build instructions, Send to instructions, and a verification summary. The release passes when a multi-file Explorer selection appears in one editor window while any work already on screen stays intact. Verify startup and file operations on Windows using the packaged artifact.

**Licensing gate.** Compare the components actually shipped in the final executable against the reviewed inventory. On the copy-only build, open **Licenses** offline and verify the complete required texts are present and readable. A missing notice, unverified redistribution right, or unmet license condition blocks handoff.

**Result.** Both editions passed local verification, including single-file startup, save conflicts on real files, and the offline licensing gate. The [desktop handoff](desktop/README.md) records the candidate hash, build commands, Explorer setup, and manual checks still open. No installer, shell registration, or public release was created.

**Depends on S1 through S4.** Review the actual executable and results before any public distribution.

## Step 6. Stabilize file access, permissions, and refresh

**Story S6.** As a user returning to a file or folder, I can tell whether it is missing or needs permission, recover access with an explicit action, and refresh without losing my edits.

**Technical approach.** Reproduce the reported issues before changing behavior. Compare the web edition and packaged WebView2 with disposable files opened by picker, drop, or Explorer where applicable. Check what changes after restart, when permission is denied or granted again, and when files are moved or modified outside the editor. Keep fixes in the file lifecycle; leave CodeMirror 5 in place so regressions can be attributed to the right change.

**Acceptance.** Cover file refresh versus sidebar refresh, session restore, unavailable access, explicit regrant, and external save conflicts. Refresh should resync only loaded directories, never re-add an unloaded directory, and never replace a dirty draft without confirmation. Verify fixes in both editions and review the results before S7.

**Depends on S5.** Use the current release candidate as a comparison. Review the fixes and regression checks as a separate change.

**Restart recovery.** The Windows picker and Explorer open flow register only explicitly selected files with the desktop host. The editor stores opaque IDs alongside the existing session handles; the host issues fresh handles for these IDs on demand. Removing a file from the sidebar removes its host record without deleting the file. For a missing or inaccessible file, or a session saved by the old browser picker, use **Locate file** to recover. Test the native Open, close, and relaunch sequence with a disposable file, and verify removal, missing-file handling, and save-back without creating duplicates.

**Add directory.** Desktop uses the Windows folder picker for **Add directory** and to recover access to an older folder. Only folders selected through the picker are remembered natively. A remembered folder can be reopened on demand after restart; unloading it removes the host record and Refresh does not re-add it. Browser mode retains its own folder picker. Check the actual Windows dialog with a disposable folder in addition to the packaged handle and refresh tests.

**Local data cleanup.** The root README documents how to clear the desktop profile, the .NET extraction cache, and the web editor's saved state in Chrome without deleting Markdown files. **Help > Clear App Data** shows the same guide offline and displays the profile and cache locations for the running EXE, including whether the extraction override is set. The guide performs no deletion. Verify both default and custom cache locations and confirm the guide matches the README.

**External edits in View mode.** Check the visible, clean, file-backed documents while the app is visible, including both reading panes. Re-read changed files without prompting for access and preserve each pane's reading position. If the file is missing or unreadable, keep the last readable version and show a notice. Do not replace the editor text or a dirty draft, and keep the pre-write conflict check for Save and Auto Save.

### S6a. Make folder access clear

**Story.** As a user expanding a folder, I can tell whether its file list is loading, empty, or unavailable, without granting write access just to read it.

| Folder state | Sidebar behavior |
| --- | --- |
| Not yet checked or loading | Expanding checks read access and tries to list files. Restore a remembered Windows folder silently if possible. Show **Loading files...** while the scan is pending. Do not prompt for write access. |
| Read access needed | Replace the disk icon with a lock and show **Folder access required**. Offer **Restore folder access** if the browser can request read access, or **Reselect folder...** if a picker is needed. On success, expand the folder and refresh its file list. |
| Missing or unreadable | Show **Folder not found** or **Couldn't read this folder**, as appropriate. Keep the last known list if there is one. Offer retry or reselection, and do not report the folder as empty. |
| Readable | Show its files even if writes are blocked. Show **No .md files found** only after a successful empty scan. Keep **New file** available; request folder write access only when the user invokes it. |

**Technical approach.** Track listing state and read access separately from write access in the shared sidebar. Reuse the serialized folder operation path for expansion, refresh, and recovery. Background refresh must not trigger permission dialogs. Desktop reselection goes through the Windows picker and must match the existing folder; choosing a different folder must not replace it or create a duplicate. Keep **Add directory** as the explicit way to add a different folder. Unloading a folder invalidates any in-flight result and forgets its saved access.

**Acceptance.** In Chrome and the packaged EXE, verify readable read-only, writable, truly empty, denied, and moved folders. Verify silent restore, cancellation, selecting the wrong folder, successful reselection, and unload during a scan. Refresh must not bring back unloaded folders, show false empty states, or alter either document in Split View. Confirm the icon has an accessible name and the recovery action works from the keyboard.

**Result.** Implemented in the shared sidebar. The packaged test used a real folder handle and verified silent restore, missing-folder feedback, retained file lists, and unload. Standalone Edge tests used controlled picker and permission responses to check a readable read-only folder, a genuinely empty folder, denial, cancellation, a different folder selection, and unload during a scan. The native Windows picker interaction still needs a manual pass.

### S6b. Check save access before entering Edit

**Story.** As a user clicking Edit on a disk-backed file, I know the app has write access before I start making changes.

**Technical approach.** Give the toolbar button and keyboard shortcut one permission check. If the selected file already has write access, enter Edit without prompting. Otherwise request access to that file, not its whole folder, as part of the user's Edit action. If denied, canceled, or unavailable, stay in View and explain why. Capture the selected file and pane before requesting access; a late result must not open a different file or disturb either reading position. In Edit mode, apply the same gate before switching to a different disk-backed file, and preserve the existing draft and selection on cancellation. Pasted text and unlinked browser copies are separate: clearly label them as not linked to disk rather than prompting for nonexistent permissions.

**Acceptance.** Verify writable files enter directly; a successful grant enters Edit on the selected file at its reading position; and denial, cancellation, a missing file, or switching the selected pane mid-request does not enter Edit or lose content. Test a later write failure and an external-save conflict with Auto Save on and off: keep the draft and the disk version intact, never show **Saved** on failure, and keep the existing save/discard/cancel close flow. Permission is not a guarantee that Windows will allow a later write. Reuse the pre-write conflict check; never automatically overwrite or merge an external change. **Save a Copy...** is a separate follow-up for review.

**Result.** Implemented in the shared editor. The access check opens and aborts a writable stream without writing or committing content. A packaged EXE test verified an actual Windows read-only file, a moved file, later write failure, and conflicts under both manual Save and Auto Save. Controlled permission responses verified file-scoped grants, denial and cancellation, stale requests, preservation of the reading position, and preservation of the current draft and selection when switching files. The standalone Edge test verified that an unlinked copy remains editable and shows that edits are not saved. Split View, live View reload, and folder-access regression checks passed.

**Manual follow-up.** On the standalone HTML in Chrome or Edge, open a disposable Markdown file with read access, click **Edit**, and exercise the real write-permission prompt: dismiss it and verify View stays open, then retry and allow it. In the EXE with Auto Save off, make a disposable edit and verify Cancel, Discard, and Save in the native close dialog. Processing of the native close dialog was not changed in S6b.

**Write-access recovery.** If WebView2 denies editing even for a file the user selected, the desktop app asks Windows to verify write access to that exact file. The native fallback accepts a host-issued file ID or a single Markdown filename in an already selected folder, never an arbitrary path from the page. It checks the saved fingerprint before atomically replacing the file, and preserves the draft on conflict or failure. Only an entry the host cannot identify offers **Reselect file...**. Cancellation or selecting a different file leaves the document and draft unchanged. On the web, **Retry write access** still makes a file-scoped browser request.

**Desktop drop access.** WebView2 passes the original Windows-backed file objects from accepted drops to the host; the host does not accept path strings from the page. The host issues the same handles used by Open and Explorer launch. The packaged test dragged in multiple files and a folder together, saved without a second picker, then restarted and edited a file from the remembered folder. Drops while a document is open still go to the sidebar only and do not replace the active draft. Reselection remains a fallback for older entries or imports without a Windows-backed file object.

**Sequencing.** Review the live View reload change on its own. Then implement and verify S6a before S6b so folder-reading problems can be distinguished from file-write permission failures. Browser and desktop fixtures can be prepared in parallel; land shared HTML changes one at a time. Pause for review after each change and before S7.

## Step 7. Migrate the editor to CodeMirror 6

**Story S7.** As a user, I can keep the same editing, preview, and file workflows while the app moves to a more actively maintained editor.

**Technical approach.** Build a small local bundle of the CodeMirror 6 modules needed for today's plain-text editing. Reuse it in the single HTML deliverable and as an embedded asset in the single EXE. No CDN is needed for the editor bundle, and the Windows build must keep its existing content security policy and offline behavior. First prove this works with CodeMirror's generated styles under the existing policy. Adapt the shared editor's text updates, history, selection, key bindings, and scroll measurements to the new API. Keep Marked, DOMPurify, and the file-access contracts unchanged. Markdown syntax coloring in the Edit pane is out of scope. See the [upstream migration guide](https://codemirror.net/docs/migration/) and [bundling example](https://codemirror.net/examples/bundle/).

**Acceptance.** Verify typing, paste, wrapping and line numbers, undo and redo (including history isolation between files), list continuation, and keyboard shortcuts. Check live preview and heading-based scroll lock in both directions on long documents, including after a pane resize. Check themes, split reading view, and the S6 file regression cases in standalone HTML and a copy-only EXE. Confirm the desktop editor makes no new external requests and the web editor bundle is loaded locally. Compare bundle size and long-file responsiveness against S6.

**Licensing and security gate.** Pin the editor modules and build tools in the lockfile. Inventory the modules and transitive dependencies actually shipped, check provenance and advisories, and carry the required notices in both deliverables. Review the bundle and regression results before replacing CodeMirror 5 in the release candidate.

**Depends on S6.** Implement after the file-workflow fixes pass review. The CodeMirror 5 GitHub repository was archived after [the project moved to Forgejo](https://discuss.codemirror.net/t/codemirrors-migration-to-forgejo/9706); the reason for migrating is that version 6 is the [more actively maintained editor](https://github.com/codemirror/codemirror5#readme).

### CodeMirror 6 evaluation — December 7, 2026

**Recommendation.** Proceed with a staged migration after S6 passes review. CodeMirror 6 is well suited to the app's plain-text editor, browser/Windows delivery model, and local asset policy. It provides supported APIs for scrolling and geometry, scheduled layout measurements, scoped keyboard handling, and bundling. No capability or build-model blocker was identified. The migration work is adapting MDFileEditor's existing behavior to those APIs, updating the asset generator and styles, and collecting the additional notices. The evaluation below establishes package and state-level feasibility; integrated UI verification remains part of S7.

| Requirement | CodeMirror 6 support | MDFileEditor integration work |
| --- | --- | --- |
| Editor/preview scroll synchronization | Scroll events, `scrollDOM`, and document/line geometry APIs | Connect these APIs to our existing heading-based mapping between source text and rendered Markdown. |
| Layout timing | Automatic view measurement and `requestMeasure()` for custom reads/writes | Schedule our heading-anchor measurements after visibility and geometry changes. |
| App shortcuts | Scoped keymaps, binding precedence, and `stopPropagation` on handled bindings | Assign Save and other app commands consistently between the editor and document listeners. |
| Single-HTML and offline-EXE builds | Standard module bundling into a browser script | Inline the generated script for the web deliverable and embed it as a local asset for desktop; update the current generator. |

These are supported integration paths described in the [view/keymap reference](https://codemirror.net/docs/ref/) and [official Rollup example](https://codemirror.net/examples/bundle/). The isolated IIFE build already confirms that the evaluated packages can be bundled for our delivery model. Remaining checks verify our implementation of these paths.

#### Source, maintenance, and trust

The canonical source is the maintainer's [CodeMirror organization on Forgejo](https://code.haverbeke.berlin/codemirror), with [development scripts and issue tracking in `dev`](https://code.haverbeke.berlin/codemirror/dev/). Implementation lives in separate package repositories such as `state`, `view`, and `commands`; applications consume their published npm releases. The [official website](https://codemirror.net/) and npm repository metadata identify this location. Marijn Haverbeke [announced the completed move on April 15, 2026](https://discuss.codemirror.net/t/codemirrors-migration-to-forgejo/9706). Archived GitHub repositories reflect that move.

The project is established and still publishing releases, but maintenance and source hosting depend heavily on one maintainer. Keep lockfiles and local package/source records; normal builds should use npm releases rather than execute scripts from a moving Git checkout. This is a reasonable dependency to adopt with the checks below, not a claim that its code has received an independent security audit.

#### Package selection, security, and licensing

The isolated proof used these exact direct pins, read from the official npm registry on the evaluation date:

| Role | Package | Evaluated version |
| --- | --- | --- |
| Runtime: document state, selection, transactions | `@codemirror/state` | `6.7.6` |
| Runtime: editor DOM, wrapping, gutters, styles | `@codemirror/view` | `6.44.2` |
| Runtime: undo/redo and editing key bindings | `@codemirror/commands` | `6.11.2` |
| Build only: single-script bundle | `rollup` | `4.70.0` |
| Build only: npm module resolution | `@rollup/plugin-node-resolve` | `16.0.3` |

Start with explicit extensions for history, selection drawing, line numbers, wrapping, and chosen key bindings. Keep the current custom list-continuation behavior. Do not add `basicSetup`, search, completion, Markdown language support, or a theme package merely to reproduce today's editor. The current Edit pane uses `text/plain`; `@codemirror/lang-markdown` and syntax coloring remain outside S7. The commands package still brings in general language infrastructure transitively. Package modularity does not imply that all parser-related dependencies disappear. See the [system guide](https://codemirror.net/docs/guide/) and [bundling example](https://codemirror.net/examples/bundle/).

The lockfile resolved 12 runtime packages. Rollup retained code from the three direct runtime packages above and these six additional packages in the proof:

| Bundled transitive package | Version | Reviewed terms |
| --- | --- | --- |
| `@codemirror/language` | `6.13.1` | MIT |
| `@lezer/common` | `1.5.7` | MIT |
| `@lezer/highlight` | `1.2.5` | MIT |
| `@marijn/find-cluster-break` | `1.0.4` | MIT |
| `style-mod` | `4.1.5` | MIT |
| `w3c-keyname` | `2.2.8` | MIT |

`@codemirror/streamparser@6.0.0`, `@lezer/lr@1.4.13`, and `crelt@1.0.7` were resolved runtime dependencies but contributed no modules to this bundle. Recompute the shipped inventory from the final bundle because different imports can change it. All nine contributing packages have a full MIT `LICENSE` file, which was inspected locally. Preserve each package's copyright and complete license text in both distributed editions. Replace the single CodeMirror 5 license resource in `desktop/MDFileEditor.csproj` with the collected CodeMirror 6 and transitive notices, and update `desktop/LicensesWindow.xaml.cs`. Build tools and their native optional packages are build dependencies, not assets to embed in the EXE.

**Checks performed.** Installed the proof with `npm install --ignore-scripts --no-audit --no-fund`, using Node `24.13.0` and npm `11.3.0`. The generated lockfile records exact transitive versions and integrity hashes. `npm audit --json` reported zero known vulnerabilities across the proof's resolved graph of 55 packages, including build dependencies. `npm audit signatures` verified registry signatures for all 55 packages and available attestations for 28. The three direct CodeMirror packages did not advertise provenance attestations in their registry metadata. Registry signatures and available attestations improve publication verification; they do not establish that the implementation is free of defects or malicious behavior. This audit covers the isolated candidate graph, not every dependency in MDFileEditor. Repeat it for the integrated lockfile and before release.

**Application security boundary.** Keep Marked, DOMPurify, the trusted local origin, host message validation, and scoped file access as they are. Editor migration does not establish preview sanitization or grant file permissions. The current desktop policy is `script-src 'self'` and `style-src 'self' 'unsafe-inline'`. CodeMirror's generated styles appear compatible with the existing style policy; no additional script or style allowance is proposed. A static scan of the proof bundle found no calls matching network APIs, `eval`, or `new Function`, and Rollup emitted no external or dynamic imports. This is a limited inspection, not a complete security audit. Actual style injection, CSP behavior, and absence of external requests still require a packaged WebView2 test. `EditorView.cspNonce` is available if style policy is tightened in a later change; it is not required by the present policy.

#### Changes required in the shared editor

The reviewed integration is in `markdown-renderer.html`, principally `setEditorValue`, `showDocument`, `initCodeMirror`, `continueMarkdownList`, the scroll-link helpers, and the Edit/View transitions. The [migration guide](https://codemirror.net/docs/migration/) explains the API change; the evaluated npm packages' declarations and implementation were also inspected.

| Current integration | Proposed CodeMirror 6 adaptation and constraint |
| --- | --- |
| `CodeMirror(...)`, options, and `.CodeMirror-*` CSS | Create an `EditorState`/`EditorView` with explicit extensions. Replace editor selectors and provide bounded height, scroll overflow, fonts, gutters, selection, and cursor styles using the existing theme variables. Check both app themes and selection when unfocused. |
| `getValue()` and `change` handler | Read `view.state.doc.toString()` and act on `update.docChanged`. Keep programmatic loads from marking the draft dirty or scheduling saves. Preserve document identity checks and the existing preview/save timers. |
| `setValue()` plus `clearHistory()` | At the existing document replacement/reset points, create a fresh state and use `view.setState(...)`. Reset by document identity even when two files contain identical text. Keep history on ordinary Edit/View toggles and theme/layout changes. Avoid introducing per-file persisted history in this migration. |
| `{line, ch}`, `getCursor()`, `setCursor()`, and text replacements | Convert to UTF-16 offsets and selection transactions. CM6 logical line numbers start at 1; the current source-heading arrays start at 0. Test emoji, CRLF input, empty files, end-of-document positions, and selections spanning lines. |
| Toolbar undo/redo and `extraKeys` | Call the `undo(view)`/`redo(view)` commands and supply history bindings. Put app-specific Enter/Save bindings before general editing bindings. A handled key command must return `true`. |
| Custom Enter/list continuation | Port the existing regular expression and marker rules as a transaction command. Return `false` when ordinary Enter should handle the input; retain ordered markers, tasks, quotes, empty-marker removal, and selection behavior. Do not replace this with parser-based Markdown editing. |
| Two-space tabs and indentation | Set the tab-width facet explicitly and preserve the current soft-tab/selection indentation behavior with deliberate bindings. Tab width alone does not specify inserted indentation. The proof does not implement Tab parity. Document and test the Escape-then-Tab focus escape described in the [Tab handling example](https://codemirror.net/examples/tab/). |
| `refresh()`, theme changes, pane resize, and hidden editor activation | Use CM6's normal layout handling and `requestMeasure()` for our custom heading-anchor measurements after the editor is visible. Adapt synchronous CM5 measurement assumptions to that lifecycle. Keep configuration changes separate from document replacement so they cannot reset history. |
| `getScrollInfo()`, `heightAtLine()`, and `lineAtHeight()` | Use `scrollDOM`, logical document lines, `lineBlockAt(...)`, and `lineBlockAtHeight(...)`. Translate between document and scroller coordinates, including padding. Preserve the existing heading anchors, proportional fallback, and loop suppression. |

**Scroll linking is supported; the heading mapping remains app code.** CM6 supplies scroll events, logical-line geometry, viewport/geometry updates, and measurement scheduling. Use those facilities to connect our source-heading and rendered-heading anchors. Since both versions virtualize long documents, retain coverage for changing offscreen height estimates: rebuild anchors after relevant document, viewport, geometry, font, and pane-size changes. Check long wrapped paragraphs, headings below the viewport, heading-count mismatches, top/bottom limits, pane dragging, and repeated entry to and exit from Edit in both ordinary and Split View. This is the most involved part of porting our existing adapter. Measure the integrated application before making performance claims.

**Shortcut integration uses standard keymap controls.** The existing document-level key listener handles Ctrl/Cmd-S without checking `defaultPrevented`. For an editor-owned Save binding, CM6 supports `stopPropagation: true` to prevent a handled shortcut from also reaching that listener. Alternatively, assign Save to the global listener or have it respect handled events. Choose one consistent ownership rule and verify one save request per shortcut. Preserve Ctrl/Cmd-E and the current Open behavior while the editor has focus. Select general editing bindings deliberately to preserve app shortcuts.

#### Packaging and measured feasibility

Build one IIFE bundle from local, pinned npm packages. Inline that generated bundle into the standalone HTML; serve the same bundle as an embedded local `.js` resource in the EXE. No separate web-side JS download or editor CDN is needed. Keep the HTML/JavaScript UI shared and make generation deterministic, with an explicit command and stale-output check. Review whether to use a template or a clearly marked generated region so vendored output is never edited by hand.

`desktop/build-editor.mjs` currently replaces two CodeMirror 5 CDN assets and expects exactly one inline app script. Update that generator to recognize the new generated bundle, inline it in the web deliverable, and emit it as a local script for desktop. Load the editor bundle before the app script and retain desktop's external-script loading policy. Remove the old CodeMirror 5 JS/CSS replacements and update dependencies, notices, and build instructions together. This is a routine asset-pipeline change: the existing EXE host already serves embedded JS assets, and its origin and file-permission contracts fit this approach.

The local proof produced one IIFE with zero Rollup warnings, external imports, or dynamic imports. It includes editor state/view, history, line numbers, wrapping, selection drawing, a small theme, selected keymaps, and the ported list command. It is a feasibility probe, not a behavior-complete migration adapter.

| Editor assets measured | Unminified bytes | Gzip bytes |
| --- | ---: | ---: |
| Current CM5 `5.65.21` core JS plus CSS | 410,775 | 109,166 |
| CM6 proof bundle, including generated-style definitions | 799,688 | 187,508 |

Gzip was applied locally for a consistent transfer comparison; the CM5 gzip input joins JS and CSS with a newline. These figures exclude the app, preview libraries, and license texts. The proof is about 389 KB larger uncompressed. No production minifier was evaluated, and this is not a prediction of the final HTML or compressed EXE size. Record final minified/unminified asset sizes, notice overhead, executable size, startup time, and long-file responsiveness against the reviewed S6 baseline before accepting a regression.

**State-level proof results.** Nine checks passed: UTF-16/line conversion; typing undo/redo; history reset for identical text on a new state; ordered-list, task-list, quote, and empty-marker behavior with undo; delegation for non-list input/selected text; and delegation for multiple selections. These checks did not instantiate a browser editor, exercise the live update listener, or verify rendering, clipboard/IME input, keyboard event propagation, scrolling, or actual file operations.

The disposable proof, lockfile, bundle, and `report.json` are retained locally under the ignored `desktop/artifacts/cm6-evaluation-2026-12-07/` directory. Its `node evaluate.mjs` command performs the state checks and bundle inspection; `npm audit --json` and `npm audit signatures` perform the recorded dependency checks. These files are evaluation evidence, not tracked release inputs. The versions, results, limits, and required migration work are recorded here so the outline does not depend on retaining that directory.

#### Sequenced migration plan and subagent assignments

**Entry condition.** Use the reviewed S6 result as the baseline. S7a–S7h below are work units within the CodeMirror migration; the existing S6-to-S7 review boundary still applies. This plan does not start implementation. Keep S7 focused on preserving the current editing and file workflows, with the same preview renderer, sanitizer, local origin, and host permission contracts.

**Dependency graph.** After S7a, S7b, S7c, and S7f can execute in parallel. S7d and S7e can execute in parallel once both S7b's bundle/fixture path and S7c's core adapter are ready. S7g joins their completed work; S7h verifies the resulting candidate.

```mermaid
flowchart TD
    S6[Reviewed S6 baseline] --> A[S7a: Baseline and contracts]
    A --> B[S7b: Build and notices]
    A --> C[S7c: Core editor adapter]
    A --> F[S7f: Regression fixtures]
    B --> D[S7d: Commands and themes]
    B --> E[S7e: Scroll and layout integration]
    C --> D[S7d: Commands and themes]
    C --> E[S7e: Scroll and layout integration]
    B --> G[S7g: Assemble both deliverables]
    D --> G
    E --> G
    F --> G
    G --> H[S7h: Verification and handoff]
```

| Work unit | Depends on | Owner and work | Work allowed in parallel | Completion evidence |
| --- | --- | --- | --- | --- |
| **S7a. Record the baseline and agree on interfaces** | Reviewed S6 | Integrator records the source revision/working diff, current HTML and EXE hashes, build commands, editor behavior, and asset/performance measurements. Agree on the editor module interface, document identity/reset rules, shortcut ownership, source-versus-generated HTML arrangement, bundle name/load order, and file ownership. | Verification subagent captures S6 behavior and prepares representative documents while the integrator defines interfaces. | Baseline records and a written interface/file-ownership agreement sufficient for the other agents to work independently. |
| **S7b. Build the bundle and collect notices** | S7a | Build/licensing subagent pins the selected packages and build tools, implements the shared bundle and web/desktop generation paths, updates embedded resources and notice collection, and documents the build command. Use a minimal editor fixture to verify script loading and generated styles under the existing desktop CSP. | S7c and S7f. After S7b completes, its owner can review downstream bundle output and prepare S7g's final inventory reconciliation while S7d/S7e proceed. | Clean locked install/build, a locally loaded editor in standalone HTML and the packaged fixture, no new external requests, exact dependency/integrity inventory, and complete collected license texts. Record sizes and evaluate minification with any added tool included in the audit. |
| **S7c. Implement the core editor adapter** | S7a | Editor subagent implements creation, text reads/updates, selections, focus, undo/redo, document identity, and fresh-state resets in separate editor source modules. Keep the existing draft/clean-baseline and save scheduling contracts. Expose the agreed change and geometry hooks for integration. | S7b and S7f. The integrator can prepare scroll-mapping fixtures and review the adapter interface. | State-level checks establish document load/reset rules, text/selection updates, UTF-16/line conversions, and history isolation even for identical-content files. Exercise live input/change hooks and mode/layout history preservation in S7d/S7e using S7b's browser fixture. |
| **S7d. Port commands, shortcuts, and appearance** | S7b, S7c | Editor subagent adds the current list continuation, ordinary Enter behavior, two-space indentation, toolbar command bindings, chosen keymaps, and light/dark styling in its owned modules. Apply the shortcut ownership rule agreed in S7a. | S7e and S7f. Command/theme preparation may start earlier against the S7a contract; browser verification requires the bundle/fixture and core adapter. | Browser fixture verifies live user-edit notifications, clean programmatic loads, list/task/quote behavior, Tab/Shift-Tab and focus escape, undo/redo, one Save action per shortcut, theme/selection/cursor styling, wrapping, and gutters. No new syntax coloring or unrelated editor features. |
| **S7e. Integrate scroll linking and layout** | S7b, S7c | Integrator adapts the shared HTML's editor calls and source-heading/preview-heading mapping to the new module, scroll/geometry hooks, and scheduled measurements. Preserve Edit/View reading position, ordinary and Split View behavior, proportional fallback, and scroll-loop suppression. | S7d and S7f. Use the default/minimal editor style while S7d is in progress, then recheck with the completed themes in S7g. | Browser integration verifies both scroll directions, long wrapped text, offscreen headings, top/bottom boundaries, heading mismatches, resizing, repeated Edit/View transitions, and history preservation across layout/mode changes. Required app controls remain connected to the adapter. |
| **S7f. Prepare regression fixtures and checks** | S7a | Verification subagent records expected outcomes on S6, prepares disposable file/profile fixtures, and adds focused checks for document history, Save/Auto Save identity and conflicts, keyboard behavior, scroll anchors, and generated output. Reuse existing checks where available. | S7b–S7e. Run component checks as each interface becomes available; final candidate verification waits for S7g. | A repeatable regression checklist/fixture set with S6 expected results, separate browser/desktop instructions, and explicit manual-only cases. Performance inputs and measurement conditions are fixed for comparison. |
| **S7g. Assemble the migration candidate** | S7b, S7d, S7e, S7f | Integrator merges the owned changes, connects final modules/styles, removes CM5 assets and API use, and generates the standalone HTML and copied-EXE candidate. Build/licensing subagent reconciles the final bundle inventory/notices; verification subagent runs a smoke check. | Final inventory review and smoke checks can run together once candidate outputs are frozen. Build browser and desktop outputs in separate staging locations. | Both deliverables originate from the same editor source and pins; the web HTML needs no adjacent editor script; the EXE needs no adjacent assets. Record hashes and size totals. Smoke checks cover typing, one Save, a document switch, isolated history, and linked scrolling. |
| **S7h. Verify and hand off the candidate** | S7g | Integrator coordinates full acceptance, resolves regressions through each file owner, records results and remaining manual checks, and updates the handoff documentation. | Verification subagent runs browser cases; integrator runs packaged Windows cases; build/licensing subagent checks final resources, signatures/advisories, and offline notices. Use independent profiles and disposable files. | Pass the existing S6 cases plus S7 editing, IME/paste/Unicode, keyboard, layout/scroll, clipboard/export/print, offline startup, and notices checks in both editions. Compare final size, startup, and long-file responsiveness with S6. Present the hashed candidate and evidence for the existing release review. |

**Ownership for parallel work.** Use the integrator plus at most three concurrent subagents:

- **Integrator:** sole writer of `markdown-renderer.html`, its app integration and scroll helpers, and this plan. Applies the source/template or generated-region decision from S7a and merges the final outputs. Generated writes to the shared HTML occur only at an agreed integration point while other edits to that file are stopped.
- **Build/licensing subagent:** owns `desktop/package.json`, `desktop/package-lock.json`, `desktop/build-editor.mjs`, build configuration, `desktop/MDFileEditor.csproj`, `desktop/LicensesWindow.xaml.cs`, and notice-generation inputs. Generates provisional outputs in its own staging directory. It supplies shared-HTML changes to the integrator instead of editing that file concurrently.
- **Editor subagent:** owns the new editor adapter, command, and theme source modules. Module filenames and exports are settled in S7a. It supplies app call-site changes to the integrator and does not modify file-access/host contracts.
- **Verification subagent:** owns fixtures, focused regression checks, and test-result records. It can review other files read-only and reports implementation fixes to their owners. Assign `desktop/README.md` and other handoff edits to one owner at a time during S7h.

**Execution waves and merge points.** First complete S7a. Then run build/licensing on S7b, editor on S7c, and verification on S7f concurrently. Once S7b and S7c are complete, the editor continues with S7d while the integrator takes S7e; verification continues independently and build/licensing reviews generated outputs and notices. Join all four outputs in S7g. Freeze that candidate for the parallel S7h checks. If a fix changes a tested output, rebuild it, record its new hash, and rerun the affected checks before handoff.

Keep the reviewed S6 artifacts and test profile available for comparison. Use separate staging outputs and disposable profiles so verification preserves the user's files and session. A failing check goes back to its owning workstream and its dependent integration point; do not bypass it by changing the existing permission, sanitization, or file-save design within S7.

**Remaining implementation acceptance checks.** Verify generated styles under the packaged CSP, browser event behavior, keyboard parity, heading-based scroll accuracy, final bundle size/minification, startup and large-file performance, and end-to-end file regressions. These checks establish that our adapter and generated deliverables preserve the app's behavior; the evaluation identified supported CM6 facilities for the required integrations. No application editor, dependency lockfile, or release artifact was migrated as part of this research.

## Dependency security and redistribution

### Verified redistribution terms

The app does not redistribute .NET/WPF or Evergreen WebView2. The notices below apply to components we actually bundle. [Microsoft's Windows binary license mapping](https://github.com/dotnet/core/blob/main/license-information-windows.md)

| Component reviewed | Terms and required action |
| --- | --- |
| .NET app host `10.0.15` | The framework-dependent launcher is MIT. Embed its `LICENSE.TXT` and `THIRD-PARTY-NOTICES.TXT`. It locates the separately installed .NET Desktop Runtime. [App host package](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64/10.0.15) |
| WebView2 SDK managed assemblies and x64 loader, candidate `1.0.4370.26` | BSD-3-Clause terms. Keep the complete `LICENSE.txt` and `NOTICE.txt` from the package, including the listed ANTLR and StringTemplate notices. Do not imply Microsoft or contributor endorsement. The installed Evergreen runtime is a separate Microsoft product and is not redistributed here. Bundling an installer or a runtime later requires separate review. [SDK package license](https://packages.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26/License), [SDK and runtime distribution](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution) |
| CodeMirror `5.65.21` (core JS/CSS only); GitHub Markdown CSS `5.5.1` | MIT. Include each package's copyright, permission text, and disclaimer. Do not load the CodeMirror 5 Markdown mode. [CodeMirror license](https://github.com/codemirror/codemirror5/blob/master/LICENSE), [GitHub Markdown CSS license](https://github.com/sindresorhus/github-markdown-css/blob/v5.5.1/license) |
| Marked `9.1.6` | MIT, with a separate original Markdown notice in the exact npm package. Copy the complete `LICENSE.md`, including John Gruber's copyright, binary redistribution conditions, and disclaimer. The minified script banner alone is insufficient. [Versioned npm archive](https://registry.npmjs.org/marked/-/marked-9.1.6.tgz), [Marked license information](https://marked.js.org/license) |
| Highlight.js `11.9.0` browser bundle and `styles/github.min.css` / `styles/github-dark.min.css` | BSD-3-Clause for the official CDN asset package. Carry its full license and preserve bundled language and theme notices. The themes credit GitHub and link to Primer syntax themes; preserve those credits and include the referenced Primer MIT notice when shipping these themes. No endorsement without permission. [Highlight.js license](https://github.com/highlightjs/highlight.js/blob/11.9.0/LICENSE), [Primer light license](https://github.com/primer/github-syntax-light/blob/master/LICENSE), [Primer dark license](https://github.com/primer/github-syntax-dark/blob/master/LICENSE) |
| DOMPurify `3.5.1` | Use the Apache-2.0 option. Bundle the unmodified upstream file and its license, retain attribution, and mark any future changes. [DOMPurify licensing](https://github.com/cure53/DOMPurify#license), [Apache-2.0 redistribution](https://www.apache.org/licenses/LICENSE-2.0) |
| Outfit and JetBrains Mono | The web edition uses Google Fonts links; the desktop build uses system fallbacks and does not ship fonts. If bundled later, keep the exact font files under SIL OFL 1.1 with their copyright and license texts. [Outfit OFL](https://github.com/google/fonts/blob/main/ofl/outfit/OFL.txt), [JetBrains Mono OFL](https://github.com/google/fonts/blob/main/ofl/jetbrainsmono/OFL.txt) |

### Required release checks

- Maintain an inventory with the exact shipped file or component, resolved version, source, integrity hash or lockfile entry, and required notices. Start with native and managed publish inputs in S1 and add assets in S2. Include transitive components, embedded assets, and extracted native files; distinguish them from build-only tools and system prerequisites. Investigate any file not accounted for by the verified package terms, rather than assuming it shares the top-level license.
- Preserve the app's Apache-2.0 license and any applicable project notices. Keep full upstream texts with vendored copies in source control, separately from the app's license. Embed the required copyright notices, license terms, attribution, and disclaimers as offline documentation in `MDFileEditor.exe`, reachable through **Licenses**. A link to our repo or to the upstream site does not replace these texts. Do not claim upstream endorsement.
- Keep the same obligations when copying third-party files into the browser edition or embedding them in an exported HTML file. Current HTML exports link to CDN assets rather than include copies. If that changes, include the applicable notices in the self-contained export too.
- Recheck terms, provenance, and notices when versions, dependencies, or build inputs change. Reconcile the inventory and notices against the final artifact in S5. If a component lacks verified redistribution permission or requires something this one-file delivery cannot satisfy, do not ship it; replace it or bring the issue back for review.
- Keep .NET/WPF and Evergreen out of the bundle. No separate agreement screen or app installer is part of this plan.

### Dependency security

Include build dependencies in advisory checks and inspect current upstream advisories for the exact resolved pins. Patch or replace packages with unresolved high-risk findings; review lower-risk findings with a mitigation or an explicit release decision. Step 2 keeps CodeMirror 5's editor core but leaves out its Markdown tokenizer because of the [reported freeze risk](https://github.com/codemirror/codemirror5/issues/7128). Rendered code still uses Highlight.js.

## Sequencing and subagent assignments

Planned review order is **S1 > S2 > S3 > S4 > S5 > S6 > S7**. Stop after each step to present the artifact or diff, checks run, unresolved issues, and any decision needed before proceeding. Wait for approval before implementation of the next step. Parallel tasks below run within the approved step.

| Step | Work that can run in parallel | Dependency and merge point |
| --- | --- | --- |
| S1 | Host agent owns the WPF project and publish settings. Verification agent checks copy-only launch, missing prerequisites, and bundle contents. | Review the small executable and its offline notices. |
| S2 | Assets agent owns version pins, provenance, and licenses. Host agent owns the local origin, navigation, and profile. Editor agent owns shared Markdown sanitization and safe DOM output. | Agree on resource names, script loading, and CSP before integrating. Run the file API check with disposable files after the packaged host and app origin are available. |
| S3 | Editor agent owns the shared import and document lifecycle edits. Verification agent owns regression fixtures for drop, delayed writes, external save conflicts, and restore. | Keep shared HTML edits under one owner. Browser testing can start before the desktop build is ready. Review the batch contract before S4. |
| S4 | Host agent owns argument parsing, instance forwarding, and WebView2 handle delivery. Editor agent owns receiving the batch and passing it to the shared importer. | Agree on the message shape, readiness signal, and error handling before implementation. Integrate and exercise both sides together after the host and editor changes land. |
| S5 | Verification agent checks the release build on Windows. Documentation agent writes the build and shortcut instructions. Licensing reviewer checks the shipped inventory and notices. | Review the same release artifact and reconcile findings before handoff. |
| S6 | Verification can reproduce issues in the browser and desktop independently. One implementation owner handles shared file lifecycle changes. | Agree on reproductions and expected outcomes before editing. Review the regression results as the baseline for S7. |
| S7 | After S7a agrees on the baseline, interfaces, and file owners, build/licensing (S7b), core editor work (S7c), and regression fixtures (S7f) run in parallel. Commands/themes (S7d) and scroll/layout integration (S7e) run in parallel after S7b and S7c. | S7g joins S7b, S7d, S7e, and S7f into one candidate; S7h verifies both editions and final notices. Follow the [detailed S7 dependency and ownership plan](#sequenced-migration-plan-and-subagent-assignments). |

Assign each changed file to one workstream at a time. Subagents can prepare tests or review contracts independently. The integrating agent owns cross-component changes, final verification, and reporting at each review gate.
