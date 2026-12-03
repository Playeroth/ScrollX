using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;

namespace ScrollX;

internal sealed class DiscordForumCapture : IDisposable
{
    private const int MinimumLaneWidth = 64;
    private readonly HashSet<ulong> seenRows = new();
    private readonly List<SKBitmap> capturedRows = new();
    private List<Lane> lanes = new();
    private List<VisibleRow> previousRows = new();
    private uint backdrop;
    private int capturedHeight;
    private int gap;
    private int rowHeight;
    private int topInset;

    internal bool HasGrid => lanes.Count >= 2;
    internal bool HasRows => capturedRows.Count > 0;
    internal int GridCenterX => (lanes[0].Left + lanes[^1].Right) / 2;

    internal Observation Observe(SKBitmap frame)
    {
        ReadOnlySpan<uint> pixels = MemoryMarshal.Cast<byte, uint>(frame.GetPixelSpan());
        int stride = frame.RowBytes / sizeof(uint);
        if (!HasGrid && !FindGrid(pixels, frame.Width, frame.Height, stride))
        {
            return default;
        }

        List<VisibleRow> rows = FindRows(pixels, frame.Height, stride);
        bool quiet = rows.Count > 0 && rows.SequenceEqual(previousRows);
        int advance = MeasureAdvance(rows, previousRows);
        previousRows = rows;

        int left = lanes[0].Left;
        int width = lanes[^1].Right - left;
        int added = 0;
        foreach (VisibleRow row in rows)
        {
            if (row.Clipped)
            {
                continue;
            }

            int height = row.Bottom - row.Top;
            rowHeight = height;
            if (seenRows.Contains(row.Key))
            {
                continue;
            }

            long nextHeight = (long)capturedHeight + height + (HasRows ? gap : 0);
            if (nextHeight > int.MaxValue / sizeof(uint) / width)
            {
                return new Observation(quiet, true, advance, 0, 0);
            }

            SKBitmap crop = new();
            if (!crop.TryAllocPixels(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque)))
            {
                crop.Dispose();
                return new Observation(quiet, true, advance, 0, 0);
            }

            using (SKCanvas canvas = new(crop))
            {
                canvas.DrawBitmap(frame, SKRect.Create(left, row.Top, width, height), SKRect.Create(width, height));
            }

            if (!HasRows)
            {
                topInset = Math.Min(gap, row.Top);
            }

            capturedRows.Add(crop);
            seenRows.Add(row.Key);
            capturedHeight = (int)nextHeight;
            added++;
        }

        int nextTop = 0;
        if (rows.Count > 0 && rowHeight > 0)
        {
            VisibleRow last = rows[^1];
            nextTop = last.Bottom > frame.Height - Math.Max(2, gap / 3) ? last.Top : last.Bottom + gap;
        }

        int margin = Math.Max(4, gap / 2);
        int reveal = nextTop > 0 ? Math.Max(0, nextTop + rowHeight + margin - frame.Height) : 0;
        int safe = Math.Max(0, nextTop - margin);
        ScrollTrace.Write($"forum lanes={lanes.Count} visibleRows={rows.Count} clippedRows={rows.Count(row => row.Clipped)} added={added} savedRows={capturedRows.Count} quiet={quiet} advance={advance} reveal={reveal} safe={safe}");
        return new Observation(quiet, false, advance, reveal, safe);
    }

    internal static int PlanScrollSteps(Observation observation, double pixelsPerStep)
    {
        if (pixelsPerStep <= 0 || observation.RevealDistance <= 0)
        {
            return 1;
        }

        int toReveal = (int)Math.Ceiling(observation.RevealDistance / pixelsPerStep);
        int safe = (int)(observation.SafeDistance / (pixelsPerStep * 1.2));
        return Math.Clamp(Math.Min(toReveal, safe), 1, NativeCapture.MaxWheelSteps);
    }

    private static int MeasureAdvance(List<VisibleRow> current, List<VisibleRow> previous)
    {
        int advance = 0;
        foreach (VisibleRow row in current)
        {
            if (row.Key == 0)
            {
                continue;
            }

            foreach (VisibleRow old in previous)
            {
                if (old.Key != row.Key || old.Top <= row.Top)
                {
                    continue;
                }

                int distance = old.Top - row.Top;
                if (advance != 0 && Math.Abs(distance - advance) > 2)
                {
                    return 0;
                }

                advance = distance;
            }
        }

        return advance;
    }

    internal SKBitmap? Compose(SKBitmap? context, Rectangle forumBounds, int imagesPerColumn)
    {
        if (!HasRows)
        {
            return null;
        }

        int rowWidth = capturedRows[0].Width;
        int columns = 1 + (capturedRows.Count - 1) / imagesPerColumn;
        int[] columnHeights = new int[columns];
        for (int index = 0; index < capturedRows.Count; index++)
        {
            columnHeights[index / imagesPerColumn] += capturedRows[index].Height + gap;
        }

        for (int column = 0; column < columns; column++)
        {
            columnHeights[column] -= gap;
        }

        int gridHeight = columnHeights.Max();
        long gridWidth = (long)rowWidth * columns;
        if (gridWidth > int.MaxValue / sizeof(uint) / gridHeight)
        {
            return null;
        }

        SKBitmap grid = new();
        if (!grid.TryAllocPixels(new SKImageInfo((int)gridWidth, gridHeight, SKColorType.Bgra8888, SKAlphaType.Opaque)))
        {
            grid.Dispose();
            return null;
        }

        using (SKCanvas gridCanvas = new(grid))
        {
            gridCanvas.Clear(new SKColor(backdrop));
            int[] columnTops = new int[columns];
            for (int index = 0; index < capturedRows.Count; index++)
            {
                int column = index / imagesPerColumn;
                SKBitmap row = capturedRows[index];
                gridCanvas.DrawBitmap(row, column * rowWidth, columnTops[column]);
                columnTops[column] += row.Height + gap;
            }
        }

        if (context == null)
        {
            return grid;
        }

        int rightInset = forumBounds.Width - lanes[^1].Right;
        int forumContentWidth = checked(lanes[0].Left + (int)gridWidth + rightInset);
        int forumAreaWidth = Math.Max(forumBounds.Width, forumContentWidth);
        int forumAreaHeight = Math.Max(forumBounds.Height, topInset + gridHeight);
        int width = context.Width + forumAreaWidth - forumBounds.Width;
        long height = (long)context.Height + forumAreaHeight - forumBounds.Height;
        if (height > int.MaxValue / sizeof(uint) / width)
        {
            grid.Dispose();
            return null;
        }

        SKBitmap result = new();
        if (!result.TryAllocPixels(new SKImageInfo(width, (int)height, SKColorType.Bgra8888, SKAlphaType.Opaque)))
        {
            grid.Dispose();
            result.Dispose();
            return null;
        }

        using SKCanvas canvas = new(result);
        canvas.Clear(new SKColor(backdrop));
        canvas.DrawBitmap(context, 0, 0);
        using (SKPaint background = new() { Color = new SKColor(backdrop) })
        {
            canvas.DrawRect(forumBounds.Left, forumBounds.Top, forumAreaWidth, forumAreaHeight, background);
        }

        int extensionWidth = forumAreaWidth - forumBounds.Width;
        int rightContextWidth = context.Width - forumBounds.Right;
        if (rightContextWidth > 0)
        {
            canvas.DrawBitmap(context,
                SKRect.Create(forumBounds.Right, forumBounds.Top, rightContextWidth, forumBounds.Height),
                SKRect.Create(forumBounds.Right + extensionWidth, forumBounds.Top, rightContextWidth, forumBounds.Height));
        }

        int extensionHeight = forumAreaHeight - forumBounds.Height;
        int footerHeight = context.Height - forumBounds.Bottom;
        if (footerHeight > 0)
        {
            canvas.DrawBitmap(context, SKRect.Create(0, forumBounds.Bottom, context.Width, footerHeight),
                SKRect.Create(0, forumBounds.Bottom + extensionHeight, context.Width, footerHeight));
        }

        canvas.DrawBitmap(grid, forumBounds.Left + lanes[0].Left, forumBounds.Top + topInset);
        grid.Dispose();
        return result;
    }

    private bool FindGrid(ReadOnlySpan<uint> pixels, int width, int height, int stride)
    {
        Dictionary<uint, int> horizontalGaps = new();
        for (int y = 0; y < height; y += 2)
        {
            uint candidate = pixels[y * stride + width / 2];
            int matches = 0, samples = 0;
            for (int x = width / 20; x < width - width / 20; x += 8)
            {
                if (pixels[y * stride + x] == candidate)
                {
                    matches++;
                }

                samples++;
            }

            if (matches * 10 >= samples * 9)
            {
                horizontalGaps[candidate] = horizontalGaps.GetValueOrDefault(candidate) + 1;
            }
        }

        foreach (KeyValuePair<uint, int> candidate in horizontalGaps.OrderByDescending(pair => pair.Value).Take(6))
        {
            List<Lane> found = new();
            int left = 0;
            for (int x = 0; x < width; x++)
            {
                int matching = 0, samples = 0;
                for (int y = 0; y < height; y += 4)
                {
                    if (pixels[y * stride + x] == candidate.Key)
                    {
                        matching++;
                    }

                    samples++;
                }

                if (matching * 10 < samples * 7)
                {
                    continue;
                }

                if (x - left >= Math.Max(MinimumLaneWidth, width / 14))
                {
                    found.Add(new Lane(left, x));
                }

                left = x + 1;
            }

            // Require card-width runs separated by a gutter and bounded on both sides.
            if (found.Count < 2 || found[0].Left == 0 ||
                found.Max(lane => lane.Width) * 4 > found.Min(lane => lane.Width) * 5)
            {
                continue;
            }

            lanes = found;
            backdrop = candidate.Key;
            gap = found[1].Left - found[0].Right;
            return true;
        }

        return false;
    }

    private List<VisibleRow> FindRows(ReadOnlySpan<uint> pixels, int height, int stride)
    {
        List<VisibleRow> rows = new();
        int top = -1, lastCardLine = -1;
        for (int y = 0; y <= height; y++)
        {
            if (y < height && IsCardLine(pixels.Slice(y * stride, stride)))
            {
                if (top < 0)
                {
                    top = y;
                }

                lastCardLine = y;
            }
            else if (top >= 0 && (y == height || y - lastCardLine >= Math.Max(3, gap / 3)))
            {
                int bottom = lastCardLine + 1;
                if (bottom - top >= Math.Max(24, gap * 2))
                {
                    bool clipped = top < 2 || bottom > height - Math.Max(2, gap / 3);
                    bool hasTitle = !clipped || top >= 2 && bottom - top >= TitleHeight;
                    ulong key = hasTitle ? Fingerprint(pixels, stride, top, bottom) : 0;
                    rows.Add(new VisibleRow(top, bottom, clipped, key));
                }

                top = -1;
            }
        }

        return rows;
    }

    private bool IsCardLine(ReadOnlySpan<uint> line)
    {
        foreach (Lane lane in lanes)
        {
            int covered = 0;
            for (int sample = 1; sample <= 5; sample++)
            {
                if (line[lane.Left + lane.Width * sample / 6] != backdrop)
                {
                    covered++;
                }
            }

            if (covered >= 4)
            {
                return true;
            }
        }

        return false;
    }

    private ulong Fingerprint(ReadOnlySpan<uint> pixels, int stride, int top, int bottom)
    {
        // Use the title and author area, which stays still while media and reactions load.
        ulong hash = 14695981039346656037;
        int background = (int)((backdrop >> 16 & 255) + (backdrop >> 8 & 255) + (backdrop & 255));
        foreach (Lane lane in lanes)
        {
            int inset = Math.Max(4, gap / 2);
            int end = Math.Min(bottom, top + TitleHeight);
            for (int y = top + inset; y < end; y++)
            {
                for (int x = lane.Left + inset; x < lane.Right - inset; x += 2)
                {
                    uint pixel = pixels[y * stride + x];
                    int brightness = (int)((pixel >> 16 & 255) + (pixel >> 8 & 255) + (pixel & 255));
                    hash = unchecked((hash ^ (Math.Abs(brightness - background) > 90 ? 1UL : 0UL)) * 1099511628211);
                }
            }
        }

        return hash;
    }

    public void Dispose()
    {
        foreach (SKBitmap row in capturedRows)
        {
            row.Dispose();
        }
    }

    private int TitleHeight => Math.Max(24, gap * 3);

    internal readonly record struct Observation(bool Quiet, bool AtCapacity, int Advance, int RevealDistance, int SafeDistance);
    private readonly record struct VisibleRow(int Top, int Bottom, bool Clipped, ulong Key);
    private readonly record struct Lane(int Left, int Right)
    {
        internal int Width => Right - Left;
    }
}
