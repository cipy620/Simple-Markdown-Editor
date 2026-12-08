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

## Step 7. Migrate the editor to CodeMirror 6

**Story S7.** As a user, I can keep the same editing, preview, and file workflows while the app moves to a more actively maintained editor.

**Technical approach.** Build a small local bundle of the CodeMirror 6 modules needed for today's plain-text editing. Reuse it in the single HTML deliverable and as an embedded asset in the single EXE. No CDN is needed for the editor bundle, and the Windows build must keep its existing content security policy and offline behavior. First prove this works with CodeMirror's generated styles under the existing policy. Adapt the shared editor's text updates, history, selection, key bindings, and scroll measurements to the new API. Keep Marked, DOMPurify, and the file-access contracts unchanged. Markdown syntax coloring in the Edit pane is out of scope. See the [upstream migration guide](https://codemirror.net/docs/migration/) and [bundling example](https://codemirror.net/examples/bundle/).

**Acceptance.** Verify typing, paste, wrapping and line numbers, undo and redo (including history isolation between files), list continuation, and keyboard shortcuts. Check live preview and heading-based scroll lock in both directions on long documents, including after a pane resize. Check themes, split reading view, and the S6 file regression cases in standalone HTML and a copy-only EXE. Confirm the desktop editor makes no new external requests and the web editor bundle is loaded locally. Compare bundle size and long-file responsiveness against S6.

**Licensing and security gate.** Pin the editor modules and build tools in the lockfile. Inventory the modules and transitive dependencies actually shipped, check provenance and advisories, and carry the required notices in both deliverables. Review the bundle and regression results before replacing CodeMirror 5 in the release candidate.

**Depends on S6.** Implement after the file-workflow fixes pass review. The CodeMirror 5 GitHub repository was archived after [the project moved to Forgejo](https://discuss.codemirror.net/t/codemirrors-migration-to-forgejo/9706); the reason for migrating is that version 6 is the [more actively maintained editor](https://github.com/codemirror/codemirror5#readme).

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
| S7 | A build and licensing reviewer can prepare the minimal bundle and dependency inventory while the editor owner adapts the UI. Verification can prepare tests against the S6 baseline. | Agree on the bundle interface before integration. Review both single-file outputs, offline behavior, notices, and regression results together. |

Assign each changed file to one workstream at a time. Subagents can prepare tests or review contracts independently. The integrating agent owns cross-component changes, final verification, and reporting at each review gate.
