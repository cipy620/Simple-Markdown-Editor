# MD File Editor for Windows

This is the Step 4 build of the [desktop plan](../DESKTOP-DEVELOPMENT-PLAN.md). It runs the [shared editor](../markdown-renderer.html) offline and accepts Markdown files from Explorer.

**Prerequisites:** Windows 11 x64, the latest patched [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), and [Evergreen WebView2](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section). The app does not install or bundle either runtime.

From `desktop`, build with Node.js/npm and the .NET SDK pinned in `global.json`:

```powershell
npm ci --ignore-scripts
dotnet publish MDFileEditor.csproj -c Release -p:RestoreLockedMode=true -o artifacts/step4
```

Copy `artifacts/step4/MDFileEditor.exe` to any folder and launch it. No adjacent DLLs or assets are needed. Desktop settings live under `%LOCALAPPDATA%\MDFileEditor\WebView2`.

## Open from Explorer

Select one or more Markdown files and drag them onto the EXE. For the optional **Send to** menu, open `shell:sendto` in Explorer and create a shortcut named **MD File Editor** that points to the EXE, with no extra arguments. Then select files and choose **Show more options > Send to > MD File Editor**. Update the shortcut if you move the EXE. The app does not create shortcuts, install a shell extension, or change file associations.

The files appear in the sidebar. The editor opens the first readable file only when nothing is open. The app accepts up to 256 paths per launch; Explorer can impose a lower limit depending on path lengths. For larger selections, send smaller batches.

## Verified

- The 1.9 MiB executable launched offline from a folder containing only the EXE on Windows 11 x64. The bundle uses the installed .NET 10 Desktop Runtime and Evergreen WebView2. Its only extracted DLL is the WebView2 SDK loader. Step 1 also checked the missing-runtime messages.
- Verified headings, tables, code highlighting, in-document links, Edit, Split View, list continuation, and persistence of the Auto Save preference. The standalone HTML passed an Edge smoke test with its pinned CDN assets. The desktop build uses system font fallbacks and blocks automatic external loads, including remote document images. HTML exports can still reference external assets.
- The offline **Licenses** view matches all 11 source texts. `package-lock.json` pins the desktop web assets; the browser's CDN assets are checked by integrity attributes. We use the Apache-2.0 option for DOMPurify and retain the full Marked/Markdown and highlighting theme notices. Only CodeMirror core is embedded, not the old Markdown mode.
- The Windows Shell EXE and shortcut drop handlers each delivered two disposable files to the packaged editor. Separate launch tests covered rapid launches, spaces and Unicode, same-named files, missing paths, saved session restore, and an active draft left untouched.
- Verified save-back for an Explorer-launched path. Closing waits for a pending write. Cancel preserves the draft, and Save on a conflict keeps the window open and leaves the disk version intact.
- The actual Explorer menu and pointer gesture are still manual checks, as are the native picker end-to-end flow and a physical drop inside the editor. A restored handle may need its browser permissions granted again.
