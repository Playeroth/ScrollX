
<p align="center">
  <img src="assets/ScrollX_Logo.png" alt="ScrollX logo" width="128">
</p>
<h1 align="center">ScrollX</h1>
Removes every other tool, but keeps Scrolling Capture with extended features for more use.

### Example features:
- Scroll Amount: Removes limit of 'Scroll Amount' that was only until 6.
- Discord Forum Row: option to capture rows and columns of Discord forum channel seamsly without cutouts.
- Option for 'max Columns': captured stitch passing the threshold will then go to next row instead, having a horizontal look rather full vertical.
- Better cancel: Right Mouse Click or ESC to cancel capture.
- Reinforce on not auto cancel: Does not make the capture cancel itself out of nowhere despite clearly having region to scroll. Does not cancel if moouse is out of range either.
- CTRL + MWheel: lets you now zoom in or out to view the capture because that isnt on main sharex.

## Disclaimer
Yes unfortunately for some i used LLM to do this Fork. So i won't tell 'i worked on it', though i directed it and its my responsability. Despite that, it was able to fullful my wish of using that tool solely on scrolling and provide more usefull cases to use, plus less annoying auto-cancel that was happening. No assets or media generated, the limit is always code for tools. Logo and name done by myself.
## Capture a page

1. Open the app you want to capture, launch ScrollX, then click **Capture**.
2. Click a window to capture it, or drag a rectangle around its scrollable area. Right-click or press **Esc** to cancel the selection.
3. ScrollX scrolls the selected window and stitches the frames. It can stop automatically when a native Windows scrollbar reports the bottom or when the Discord pane stops moving during mouse-wheel capture. Right-click or press **Esc** to finish and preview the image captured so far. If you switch apps, capture pauses unless Discord has already reached a stable bottom.
4. Hold **Ctrl** and use the mouse wheel to zoom in or out in the preview. Use **Save PNG…** to choose a local file or **Copy** to put the image on the Windows clipboard.

Use **Options** to adjust the scroll method, delays, and capture border. The app stores these settings in `%LOCALAPPDATA%\ScrollX\settings.json`.



## Requirements

- **Running `ScrollX.exe`:** Windows x64 with the [.NET 10 Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) installed (the release executable is framework-dependent).
- **Building from source:** Windows x64 with the .NET 10 SDK installed.

## Build and run

With the .NET 10 SDK installed on Windows, run these commands from the repository root:

```powershell
dotnet build ScrollX.sln
dotnet run --project src/ScrollX.csproj
```

To publish a framework-dependent x64 Release build as a single executable (~28 MB, requires the .NET 10 Runtime), run:

```powershell
./publish.ps1
```

The executable is written to `artifacts/Release/ScrollX.exe`. To publish a Debug build for testing, run `./publish.ps1 Debug`; its files are written to `artifacts/Debug`.

ScrollX is based on ShareX. See [LICENSE.txt](LICENSE.txt) and [third-party licenses](Licenses).
