## Fork of ShareX
Example extended features:
- Scroll Amount: Removes limit of 'Scroll Amount' that was only until 6.
- Discord Forum Row: option to capture rows and columns of Discord forum channel seamsly without cutouts.
- Option for 'max Columns': captured stitch passing the threshold will then go to next row instead, having a horizontal look rather full vertical.

# ScrollX

ScrollX is a Windows app for capturing and stitching scrolling screenshots.

## Capture a page

1. Open the app you want to capture, launch ScrollX, then click **Capture**.
2. Click a window to capture it, or drag a rectangle around its scrollable area. Right-click or press **Esc** to cancel the selection.
3. ScrollX scrolls the selected window and stitches the frames. It can stop automatically when a native Windows scrollbar reports the bottom or when the Discord pane stops moving during mouse-wheel capture. Right-click or press **Esc** to finish and preview the image captured so far. If you switch apps, capture pauses unless Discord has already reached a stable bottom.
4. Hold **Ctrl** and use the mouse wheel to zoom in or out in the preview. Use **Save PNG…** to choose a local file or **Copy** to put the image on the Windows clipboard.

Use **Options** to adjust the scroll method, delays, and capture border. The app stores these settings in `%LOCALAPPDATA%\ScrollX\settings.json`.

Enable **Stitch rows** in **Options** to lay out the next capture as a single image with side-by-side columns. **Images per column** sets how many frames that contribute new rows make up a full column. ScrollX divides the rows from full groups evenly across their columns so the image reads down each column and continues on the right without repeating any rows. The final partial column uses the remaining rows, with transparent space underneath in the saved PNG.

For mouse-wheel capture, point at the selected scrollable area. In Discord, scrolling continues at the last point inside the selection if you move the pointer away while Discord stays in the foreground.

**Scroll amount** controls how far ScrollX advances between captured frames. If the amount is too large for consecutive frames to overlap, lower it so ScrollX can stitch the frames together.

Enable **Discord Forums capture (experimental)** in **Options** and open a Discord desktop forum in Gallery View. **Images per column** controls both scrolling capture layouts. A value of 6 puts six complete forum rows down one output column, then continues at the top of the next column on the right. First, click Discord to include the whole window or drag to choose the output area. Then drag around the scrolling gallery inside that area, below the fixed header and including both side margins. Leave enough height for a full row of cards. ScrollX uses measured scroll distances to bring clipped rows into view. The captured header and sidebars appear once around the expanded gallery.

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
