# ScrollX

ScrollX is a Windows app for capturing and stitching scrolling screenshots.

## Capture a page

1. Open the app you want to capture, launch ScrollX, then click **Capture**.
2. Click a window to capture it, or drag a rectangle around its scrollable area. Right-click or press **Esc** to cancel the selection.
3. ScrollX scrolls the selected window and stitches the frames. It can stop automatically when a native Windows scrollbar reports the bottom or when the Discord pane stops moving during mouse-wheel capture. Right-click or press **Esc** to finish and preview the image captured so far. If you switch apps, capture pauses unless Discord has already reached a stable bottom.
4. Hold **Ctrl** and use the mouse wheel to zoom in or out in the preview. Use **Save PNG…** to choose a local file or **Copy** to put the image on the Windows clipboard.

Use **Options** to adjust the scroll method, delays, and capture border. The app stores these settings in `%LOCALAPPDATA%\ScrollX\settings.json`.

Enable **Stitch rows** in **Options** to lay out the next capture as a single image with side-by-side columns. Set **Images per column** to choose how many stitched frames go into each column before the capture continues at the top of the column to its right. Only frames that contribute new rows count. Each column starts with the full viewport of its first frame, so adjacent columns share the overlap between those frames. Space beneath shorter columns is transparent in the saved PNG.

For mouse-wheel capture, point at the selected scrollable area. In Discord, scrolling continues at the last point inside the selection if you move the pointer away while Discord stays in the foreground.

**Scroll amount** controls how far ScrollX advances between captured frames. If the amount is too large for consecutive frames to overlap, lower it so ScrollX can stitch the frames together.

## Build and run

Install the .NET 10 SDK on Windows, then run these commands from the repository root.

```powershell
dotnet build ScrollX.sln
dotnet run --project ScrollX/ScrollX.csproj
```

To publish an x64 build that includes the .NET runtime, run the following command. Use `win-arm64` for an ARM64 build.

```powershell
dotnet publish ScrollX/ScrollX.csproj -c Release -r win-x64 --self-contained -o artifacts/ScrollX
```

ScrollX is based on ShareX. See [LICENSE.txt](LICENSE.txt) and [third-party licenses](Licenses).
