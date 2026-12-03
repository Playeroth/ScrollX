# ScrollX

ScrollX is a Windows app for capturing and stitching scrolling screenshots.

## Capture a page

1. Open the app you want to capture, launch ScrollX, then click **Capture**.
2. Click a window to capture it, or drag a rectangle around its scrollable area. Right-click or press **Esc** to cancel the selection.
3. ScrollX scrolls the selected window and stitches the frames. It can stop automatically when a native Windows scrollbar reports the bottom or when the Discord pane stops moving during mouse-wheel capture. Right-click or press **Esc** to finish and preview the image captured so far. If you switch apps, capture pauses until the selected window is active again.
4. Preview the result, then use **Save PNG…** to choose a local file or **Copy** to put the image on the Windows clipboard.

Use **Options** to adjust the scroll method, delays, and capture border. The app stores these settings in `%LOCALAPPDATA%\ScrollX\settings.json`.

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
