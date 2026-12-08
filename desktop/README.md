# MD File Editor for Windows

The Windows build runs the [shared editor](../markdown-renderer.html) offline and accepts Markdown files from Explorer. It does not require an installer.

**Prerequisites:** Windows 11 x64, the latest patched [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), and [Evergreen WebView2](https://developer.microsoft.com/en-us/microsoft-edge/webview2/#download-section). The app does not install or bundle either runtime.

From `desktop`, build with Node.js/npm and the .NET SDK pinned in `global.json`:

```powershell
npm ci --ignore-scripts
dotnet publish MDFileEditor.csproj -c Release -p:RestoreLockedMode=true -o artifacts/release
```

Copy `artifacts/release/MDFileEditor.exe` to any folder and launch it. No adjacent DLLs or assets are needed. Desktop settings live under `%LOCALAPPDATA%\MDFileEditor\WebView2`.

## Open from Explorer

Select one or more Markdown files and drag them onto the EXE. For the optional **Send to** menu, open `shell:sendto` in Explorer and create a shortcut named **MD File Editor** that points to the EXE, with no extra arguments. Then select files and choose **Show more options > Send to > MD File Editor**. Update the shortcut if you move the EXE. The app does not create shortcuts, install a shell extension, or change file associations.

The files appear in the sidebar. The editor opens the first readable file only when nothing is open. The app accepts up to 256 paths per launch; Explorer can impose a lower limit depending on path lengths. For larger selections, send smaller batches.

The desktop **File > Open** menu and editor toolbar use the Windows picker. Files selected there or brought in through Explorer reopen automatically if still accessible. Older sessions may need **Locate file** once. To view the bundled notices, choose **Help > Third-Party Licenses**.

The sidebar **+** uses the Windows folder picker. Folders added this way can reopen on demand after restart, and unloading a folder forgets its saved access without touching the files on disk.

See [Clear app data](../README.md#clear-app-data) or **Help > Clear App Data** for instructions to reset the desktop or web edition.

## Release Verification

The Step 5 candidate is 2,076,313 bytes. SHA-256: `fa53acb35c5b7e1de917d0550fae3dda25836f1b768a6b7fc3f90db1b388ff7f`.

- **Copy-only startup:** Launched with external name resolution blocked, from a folder containing only the EXE, on Windows 11 x64 (build 26300.10075) with .NET Desktop Runtime 10.0.15 and WebView2 158.0.4370.61. The only extracted DLL was the WebView2 SDK loader.
- **Files:** Opened two real Markdown files from launch arguments in one window. A later launch added a file without replacing the active draft. Save and Auto Save stopped on external changes; reload showed the disk version. Missing files produced a visible error without recreating the file. A persistent browser directory handle restored its sidebar and active document after restart.
- **Editing and output:** Verified independent scrolling in Split View, the Copy HTML payload and feedback, an HTML export written to disk, and that Print exited Edit before requesting printing. WebView2 produced a PDF. The standalone HTML passed an Edge smoke test with its pinned CDN dependencies.
- **Bundle and licensing:** The bundle contains the app and its metadata, two WebView2 SDK assemblies, and the x64 loader, not the .NET Desktop Runtime or Evergreen WebView2. The SDK binaries and all 11 embedded web assets matched their sources byte for byte. All 11 full license and notice texts matched both in the bundle and in the offline **Licenses** window. npm and NuGet reported no known vulnerabilities at verification time. See the [dependency inventory and terms](../DESKTOP-DEVELOPMENT-PLAN.md#dependency-security-and-redistribution).

The desktop build blocks automatic external loads, including remote document images; exported HTML can still reference external assets. A restored file or folder may need permission granted again.

## Manual Checks Before Public Distribution

- In Explorer, select two Markdown files and try both dropping them onto the EXE and using **Send to**. Confirm both appear in one sidebar and repeat with an unsaved document already open. Step 4 exercised the Windows Shell drop handlers for both targets; the actual pointer gesture and menu remain to be checked.
- Use the native picker to add a physical directory, drop multiple files into the sidebar, and restart. Confirm the directory restores and access can be granted again if needed.
- Copy HTML and paste it into another app, then open the native Print dialog from Edit mode and cancel. The automated checks did not write to the system clipboard or interact with the print dialog.
- For distribution beyond this PC, repeat the copy-only launch on another Windows 11 x64 machine with just the two prerequisites installed.
