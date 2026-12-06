# MD File Editor for Windows

This is the Step 2 build of the [desktop plan](../DESKTOP-DEVELOPMENT-PLAN.md). It runs the [shared editor](../markdown-renderer.html) offline. Explorer launch integration is not included yet.

**Prerequisites:** Windows 11 x64, the latest patched [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), and [Evergreen WebView2](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section). The app does not install or bundle either runtime.

From `desktop`, build with Node.js/npm and the .NET SDK pinned in `global.json`:

```powershell
npm ci --ignore-scripts
dotnet publish MDFileEditor.csproj -c Release -p:RestoreLockedMode=true -o artifacts/step2
```

Copy `artifacts/step2/MDFileEditor.exe` to any folder and launch it. No adjacent DLLs or assets are needed. Desktop settings live under `%LOCALAPPDATA%\MDFileEditor\WebView2`.

## Verified

- The 1.9 MiB executable launched offline from a folder containing only the EXE on Windows 11 x64. The bundle uses the installed .NET 10 Desktop Runtime and Evergreen WebView2. Its only extracted DLL is the WebView2 SDK loader. Step 1 also checked the missing-runtime messages.
- Verified headings, tables, code highlighting, in-document links, Edit, Split View, list continuation, and persistence of the Auto Save preference. The standalone HTML passed an Edge smoke test with its pinned CDN assets. The desktop build uses system font fallbacks and blocks automatic external loads, including remote document images. HTML exports can still reference external assets.
- The offline **Licenses** view matches all 11 source texts. `package-lock.json` pins the desktop web assets; the browser's CDN assets are checked by integrity attributes. We use the Apache-2.0 option for DOMPurify and retain the full Marked/Markdown and highlighting theme notices. Only CodeMirror core is embedded, not the old Markdown mode.
- With Evergreen `158.0.4370.61`, a temporary test build delivered read-only and read/write handles to the embedded editor's origin. A write changed only the writable fixture. IndexedDB restored the saved handle after restart, but its permissions reverted to `prompt`. The normal build has no host-message bridge.
- File and directory picker APIs and the drop-handle API were present. A completed native picker selection, real multi-file drop, and behavior on older Evergreen versions were not verified. The toolbar's save-back workflow and Explorer handoff remain later steps.
