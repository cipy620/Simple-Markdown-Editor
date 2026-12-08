# Simple Markdown Editor
View and edit Markdown files locally.

- **Web:** Open [markdown-renderer.html](markdown-renderer.html) in a browser. The HTML loads its pinned editor assets from a CDN.
- **Windows:** Copy and run a single EXE. See the [desktop build and setup instructions](desktop/README.md).

## Clear app data

### Windows desktop app

1. Save any changes you want to keep and close MD File Editor.
2. In File Explorer, enter `%LOCALAPPDATA%\MDFileEditor` in the address bar. Delete the `WebView2` folder and any old copies you made of it. This clears remembered file and folder paths, access grants, settings, and cache without deleting your Markdown files. If Windows says the folder is in use, wait a moment after closing the app and retry.
3. In File Explorer, enter `%TEMP%\.net`. If it exists, delete only the `MDFileEditor` folder (or the matching name if you renamed the EXE). This is the extracted library cache. Do not delete the entire `.net` folder. If the app's Help guide shows a custom cache location, use that location instead.
4. For a full removal, also delete the EXE and any shortcuts you created, including a shortcut in `shell:sendto`. Remove any HTML exports or PDFs you no longer want separately. If you're just resetting the app, keep the EXE. For privacy, also remove these specific deleted items from the Recycle Bin.

### How to check the .NET cache location

`DOTNET_BUNDLE_EXTRACT_BASE_DIR` is an optional Windows environment variable that changes where .NET extracts bundled libraries. Most users never set it. The app's Help > Clear App Data guide shows the paths for the running copy.

To check the setting yourself, open PowerShell normally and run:

```powershell
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
```

If nothing prints, use the default cache location in step 3. If it prints a path, open that path in Explorer and delete only the app's matching subfolder, if present. This command only displays the setting; it does not change or delete anything.

### Web edition in Chrome

Save your edits and close other tabs running the editor first.

- To clear browser-wide site data, use the Chrome profile you used for the editor. Close the editor tab, press Ctrl+Shift+Delete, choose All time, and select Cookies and other site data. Uncheck unrelated categories. Clearing history or cached images alone is not enough. This can sign you out of other sites.
- To clear only the editor's saved state, open the editor in Chrome and press F12. In Application > IndexedDB, select `MDEditorSession` and click Delete database. In Application > Local Storage, select the editor's entry and delete the `mdEditorAutoSave` key. This is useful when you open `markdown-renderer.html` directly from disk. Reopen the page to verify that the sidebar is empty.

Chrome cleanup does not remove the desktop app's WebView2 profile, Markdown files, or downloaded exports.

## License
This project is licensed under the Apache License 2.0.
