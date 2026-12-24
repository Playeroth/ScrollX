#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Bitmap = SkiaSharp.SKBitmap;

namespace ScrollX
{
    internal class ScrollingCaptureManager : IDisposable
    {
        public ScrollingCaptureOptions Options { get; }
        public Bitmap? Result { get; private set; }
        public bool IsCapturing => captureStop != null;
        public bool MissedOverlap { get; private set; }

        private Bitmap? previousScreenshot;
        private readonly List<int> stitchedImageEnds = new();
        private CancellationTokenSource? captureStop;
        private ScrollingCaptureStatus status;
        private int bestMatchCount, bestMatchIndex, bestIgnoreBottomOffset;
        public ScrollingCaptureManager(ScrollingCaptureOptions options) => Options = options;

        public void Dispose()
        {
            Reset();
        }

        private void Reset(bool keepResult = false)
        {
            if (previousScreenshot != null)
            {
                previousScreenshot.Dispose();
                previousScreenshot = null;
            }

            if (!keepResult)
            {
                stitchedImageEnds.Clear();
                Result?.Dispose();
                Result = null;
            }
        }

        public async Task<ScrollingCaptureStatus> StartCapture(CapturePicker.Selection selection, Rectangle? forumBounds = null)
        {
            if (IsCapturing)
            {
                return status;
            }

            using CancellationTokenSource stop = new();
            captureStop = stop;
            CancellationToken token = stop.Token;
            status = ScrollingCaptureStatus.Cancelled;
            MissedOverlap = false;
            bestMatchCount = 0;
            bestMatchIndex = 0;
            bestIgnoreBottomOffset = 0;
            Reset();

            ScrollingCaptureRegionWindow? regionWindow = null;
            try
            {
                using CaptureStopInput stopInput = new(selection.Window, StopCapture);
                NativeCapture.Activate(selection.Window);
                if (Options.ShowRegion)
                {
                    regionWindow = new ScrollingCaptureRegionWindow(forumBounds ?? selection.Bounds);
                    regionWindow.Show();
                }

                await Task.Delay(Options.StartDelay, token);
                if (Options.DiscordForumCapture)
                {
                    return forumBounds is { } forum && selection.Bounds.Contains(forum)
                        ? await CaptureDiscordForumAsync(selection, forum, token)
                        : ScrollingCaptureStatus.ForumGridNotFound;
                }

                bool scrollToTop = Options.AutoScrollTop;
                const int maxQuietScrolls = 2;
                using DiscordScrollEnd? discordEnd = Options.ScrollMethod == ScrollMethod.MouseWheel
                    ? DiscordScrollEnd.TryCreate(selection.Window)
                    : null;
                ScrollTrace.Write($"capture begin method={Options.ScrollMethod} amount={Options.ScrollAmount} region={selection.Bounds.Width}x{selection.Bounds.Height} delay={Options.ScrollDelay} discordProbe={discordEnd != null}");
                int attempt = 0;
                int quietScrolls = 0;
                bool scrolledSinceFrame = false;
                Point wheelTarget = selection.Cursor;
                bool retryingFrame = false;

                while (!token.IsCancellationRequested)
                {
                    int delay = Options.ScrollDelay;
                    if (!NativeCapture.Exists(selection.Window))
                    {
                        ScrollTrace.Write($"capture window closed resultHeight={Result?.Height ?? 0}");
                        return Result == null ? ScrollingCaptureStatus.Failed : ScrollingCaptureStatus.PartiallySuccessful;
                    }

                    if (!CanCapture(selection))
                    {
                        bool foreground = NativeCapture.IsForeground(selection.Window);
                        if (!foreground && discordEnd?.HasQuietBottom == true && Result != null)
                        {
                            ScrollTrace.Write($"capture finished on focus loss resultHeight={Result.Height}");
                            break;
                        }

                        ScrollTrace.Write($"capture paused foreground={foreground}");
                        discordEnd?.Reset();
                        quietScrolls = 0;
                        scrolledSinceFrame = false;
                        retryingFrame = false;
                        await Task.Delay(Options.ScrollDelay, token);
                        continue;
                    }

                    if (scrollToTop)
                    {
                        scrollToTop = false;
                        ScrollToTop(selection);
                    }
                    else
                    {
                        Point? pointer = GetScrollPoint(selection);
                        Point scrollPoint = pointer ?? wheelTarget;
                        bool nativeAtBottom = NativeCapture.IsAtScrollBottom(NativeCapture.WindowAt(scrollPoint, selection.Window)) == true;

                        Bitmap frame = NativeCapture.Capture(selection.Bounds);
                        if (token.IsCancellationRequested || !CanCapture(selection))
                        {
                            frame.Dispose();
                            discordEnd?.Reset();
                            quietScrolls = 0;
                            scrolledSinceFrame = false;
                            retryingFrame = false;
                            continue;
                        }

                        bool discordCapture = discordEnd != null;
                        (bool quietViewport, bool retry) = await Task.Run(() => ProcessFrame(frame, discordCapture, !retryingFrame));
                        retryingFrame = retry;
                        if (retry)
                        {
                            await Task.Delay(120, token);
                            continue;
                        }

                        if (!token.IsCancellationRequested && CanCapture(selection))
                        {
                            Point? currentPointer = GetScrollPoint(selection);
                            Point next = currentPointer ?? wheelTarget;
                            bool sameTarget = next == scrollPoint;
                            if (discordEnd == null)
                            {
                                quietScrolls = scrolledSinceFrame && quietViewport && sameTarget
                                    ? quietScrolls + 1
                                    : 0;
                            }

                            bool atBottom = (nativeAtBottom && sameTarget) ||
                                discordEnd?.ShouldStop(next, quietViewport && sameTarget) == true ||
                                (discordEnd == null && quietScrolls >= maxQuietScrolls);
                            if (atBottom && Result != null)
                            {
                                ScrollTrace.Write($"capture stopped automatically attempt={attempt} quietScrolls={quietScrolls} resultHeight={Result.Height}");
                                break;
                            }

                            bool directed = currentPointer == null;
                            if (!directed || NativeCapture.SendWheelToWindow(selection.Window, next, -NativeCapture.WheelDelta * Options.ScrollAmount))
                            {
                                if (!directed)
                                {
                                    Scroll(selection, next);
                                    wheelTarget = next;
                                }

                                scrolledSinceFrame = true;
                                discordEnd?.WheelSent();
                                ScrollTrace.Write($"scroll sent attempt={++attempt} directed={directed} observedWheelEvents={stopInput.ObservedWheelEvents} resultHeight={Result?.Height ?? 0}");
                            }
                            else
                            {
                                scrolledSinceFrame = false;
                            }

                            if (quietViewport && sameTarget)
                            {
                                delay = Math.Min(delay, 150);
                            }
                        }
                        else
                        {
                            discordEnd?.Reset();
                            quietScrolls = 0;
                            scrolledSinceFrame = false;
                            ScrollTrace.Write($"scroll skipped cancelled={token.IsCancellationRequested}");
                        }
                    }

                    await Task.Delay(delay, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ScrollTrace.Write($"capture cancelled resultHeight={Result?.Height ?? 0}");
            }
            finally
            {
                regionWindow?.Close();
                Reset(true);
                captureStop = null;
            }

            return status;
        }

        public void StopCapture()
        {
            if (captureStop is { IsCancellationRequested: false } stop)
            {
                _ = stop.CancelAsync();
            }
        }

        private async Task<ScrollingCaptureStatus> CaptureDiscordForumAsync(CapturePicker.Selection selection,
            Rectangle forumBounds, CancellationToken token)
        {
            using DiscordScrollEnd? scrollEnd = DiscordScrollEnd.TryCreate(selection.Window);
            if (scrollEnd == null)
            {
                return ScrollingCaptureStatus.ForumGridNotFound;
            }

            using DiscordForumCapture forum = new();
            int quietSteps = 0, missingGridFrames = 0, stepsWithoutRows = 0;
            int lastSteps = 0;
            double pixelsPerStep = 0;
            bool atCapacity = false;
            bool scrollToTop = Options.AutoScrollTop;
            bool targetLost = false;
            Bitmap? context = null;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (!NativeCapture.Exists(selection.Window))
                    {
                        targetLost = true;
                        break;
                    }

                    if (!CanCapture(selection))
                    {
                        scrollEnd.Reset();
                        quietSteps = 0;
                        lastSteps = 0;
                        pixelsPerStep = 0;
                        await Task.Delay(Options.ScrollDelay, token);
                        continue;
                    }

                    if (scrollToTop)
                    {
                        scrollToTop = false;
                        ScrollToTop(selection with { Cursor = new Point(forumBounds.Left + forumBounds.Width / 2,
                            forumBounds.Top + forumBounds.Height / 2) });
                        await Task.Delay(Options.ScrollDelay, token);
                        continue;
                    }

                    context ??= NativeCapture.Capture(selection.Bounds);
                    using Bitmap frame = NativeCapture.Capture(forumBounds);
                    DiscordForumCapture.Observation observation = await Task.Run(() => forum.Observe(frame));
                    if (!forum.HasGrid)
                    {
                        if (++missingGridFrames >= 3)
                        {
                            break;
                        }

                        await Task.Delay(Options.ScrollDelay, token);
                        continue;
                    }

                    if (observation.AtCapacity)
                    {
                        atCapacity = true;
                        break;
                    }

                    if (token.IsCancellationRequested || !CanCapture(selection))
                    {
                        continue;
                    }

                    Point point = new(forumBounds.Left + forum.GridCenterX, forumBounds.Top + forumBounds.Height / 2);
                    quietSteps = lastSteps > 0 && observation.Quiet ? quietSteps + 1 : 0;
                    stepsWithoutRows = lastSteps > 0 && !forum.HasRows ? stepsWithoutRows + 1 : 0;
                    if (quietSteps >= 3 || stepsWithoutRows >= 12 || scrollEnd.ShouldStop(point, observation.Quiet))
                    {
                        break;
                    }

                    if (lastSteps > 0 && observation.Advance > 0)
                    {
                        pixelsPerStep = (double)observation.Advance / lastSteps;
                    }

                    int steps = DiscordForumCapture.PlanScrollSteps(observation, pixelsPerStep);
                    lastSteps = 0;
                    if (NativeCapture.SendWheelToWindow(selection.Window, point, -steps * NativeCapture.WheelDelta))
                    {
                        lastSteps = steps;
                        scrollEnd.WheelSent();
                        ScrollTrace.Write($"forum scroll steps={steps} pixelsPerStep={pixelsPerStep:F1}");
                    }
                    else if (CanCapture(selection))
                    {
                        targetLost = true;
                        break;
                    }

                    await Task.Delay(Options.ScrollDelay, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch
            {
                context?.Dispose();
                throw;
            }

            using (context)
            {
                Rectangle relativeForum = new(forumBounds.Left - selection.Bounds.Left, forumBounds.Top - selection.Bounds.Top,
                    forumBounds.Width, forumBounds.Height);
                Result = await Task.Run(() => forum.Compose(context, relativeForum, Options.ImagesPerColumn));
            }
            if (Result == null)
            {
                return forum.HasRows ? ScrollingCaptureStatus.Failed :
                    token.IsCancellationRequested ? ScrollingCaptureStatus.Cancelled : ScrollingCaptureStatus.ForumGridNotFound;
            }

            return atCapacity || targetLost ? ScrollingCaptureStatus.PartiallySuccessful : ScrollingCaptureStatus.Successful;
        }

        private static void ScrollToTop(CapturePicker.Selection selection)
        {
            NativeCapture.PressKey(0x24); // Home
            NativeCapture.SendScroll(NativeCapture.WindowAt(selection.Cursor, selection.Window), 6); // SB_TOP
        }

        // Layout the completed image so overlap detection always works with a continuous strip.
        public bool CropResult(SKRectI bounds)
        {
            if (Result is not { } source)
            {
                return false;
            }

            int left = Math.Clamp(bounds.Left, 0, source.Width);
            int top = Math.Clamp(bounds.Top, 0, source.Height);
            int right = Math.Clamp(bounds.Right, 0, source.Width);
            int bottom = Math.Clamp(bounds.Bottom, 0, source.Height);
            if (right - left < 1 || bottom - top < 1 ||
                (left == 0 && top == 0 && right == source.Width && bottom == source.Height))
            {
                return false;
            }

            using Bitmap cropped = new();
            if (!source.ExtractSubset(cropped, new SKRectI(left, top, right, bottom)))
            {
                return false;
            }

            // Copy out of the shared subset buffer so the old full bitmap can be freed immediately.
            Bitmap standalone = cropped.Copy();
            if (standalone == null)
            {
                return false;
            }

            source.Dispose();
            Result = standalone;
            return true;
        }

        public bool TryArrangeResultInColumns()
        {
            if (Result is not { } strip || !Options.StitchRows ||
                stitchedImageEnds.Count <= Options.ImagesPerColumn)
            {
                return true;
            }

            int imagesPerColumn = Options.ImagesPerColumn;
            int fullColumns = stitchedImageEnds.Count / imagesPerColumn;
            int rowsInFullColumns = stitchedImageEnds[fullColumns * imagesPerColumn - 1];
            int remainingRows = strip.Height - rowsInFullColumns;
            int columns = fullColumns + (remainingRows > 0 ? 1 : 0);
            int columnHeight = Math.Max(1 + (rowsInFullColumns - 1) / fullColumns, remainingRows);

            long outputWidth = (long)strip.Width * columns;
            if (outputWidth > int.MaxValue / 4 / columnHeight)
            {
                return false;
            }

            Bitmap grid = new();
            try
            {
                if (!grid.TryAllocPixels(new SKImageInfo((int)outputWidth, columnHeight, SKColorType.Bgra8888, SKAlphaType.Premul)))
                {
                    return false;
                }

                using (SKCanvas canvas = new(grid))
                {
                    canvas.Clear(SKColors.Transparent);
                    int top = 0;
                    for (int column = 0; column < columns; column++)
                    {
                        // Divide the strip into consecutive ranges so every row is used exactly once.
                        int bottom = column < fullColumns
                            ? (int)((long)(column + 1) * rowsInFullColumns / fullColumns)
                            : strip.Height;
                        int height = bottom - top;
                        canvas.DrawBitmap(strip,
                            SKRect.Create(0, top, strip.Width, height),
                            SKRect.Create(column * strip.Width, 0, strip.Width, height));
                        ScrollTrace.Write($"grid column={column + 1} sourceTop={top} sourceHeight={height}");
                        top = bottom;
                    }
                }

                Result = grid;
                strip.Dispose();
                return true;
            }
            finally
            {
                if (Result != grid)
                {
                    grid.Dispose();
                }
            }
        }

        private static bool CanCapture(CapturePicker.Selection selection) =>
            NativeCapture.IsForeground(selection.Window) && NativeCapture.DesktopBounds.Contains(selection.Bounds);

        private Point? GetScrollPoint(CapturePicker.Selection selection)
        {
            if (Options.ScrollMethod != ScrollMethod.MouseWheel)
            {
                return selection.Cursor;
            }

            // The wheel follows the pointer, even when another app is in the foreground.
            Rectangle area = Rectangle.Inflate(selection.Bounds, 1, 1);
            return NativeCapture.TryGetCursor(out Point point) && area.Contains(point) &&
                NativeCapture.IsPointOver(selection.Window, point) ? point : null;
        }

        private void Scroll(CapturePicker.Selection selection, Point scrollPoint)
        {
            switch (Options.ScrollMethod)
            {
                case ScrollMethod.MouseWheel:
                    NativeCapture.SendWheel(-NativeCapture.WheelDelta * Options.ScrollAmount);
                    break;
                case ScrollMethod.DownArrow:
                    for (int i = 0; i < Options.ScrollAmount; i++)
                    {
                        NativeCapture.PressKey(0x28); // Down
                    }
                    break;
                case ScrollMethod.PageDown:
                    NativeCapture.PressKey(0x22); // Page Down
                    break;
                case ScrollMethod.ScrollMessage:
                    nint scrollWindow = NativeCapture.WindowAt(scrollPoint, selection.Window);
                    for (int i = 0; i < Options.ScrollAmount; i++)
                    {
                        if (!NativeCapture.SendScroll(scrollWindow, 1)) // SB_LINEDOWN
                        {
                            break;
                        }
                    }
                    break;
            }
        }

        // Owns the frame even when it cannot contribute rows. The next distinct frame can still be stitched.
        private (bool Quiet, bool Retry) ProcessFrame(Bitmap frame, bool discordCapture, bool canRetry)
        {
            bool quietViewport = false;
            if (previousScreenshot is { } previous && previous.Info == frame.Info)
            {
                if (previous.GetPixelSpan().SequenceEqual(frame.GetPixelSpan()))
                {
                    ScrollTrace.Write($"frame unchanged");
                    frame.Dispose();
                    return (true, false);
                }

                quietViewport = ViewportDifference.Compare(previous, frame).IsQuiet;
                if (discordCapture && quietViewport && Result != null)
                {
                    frame.Dispose();
                    return (true, false);
                }
            }

            Bitmap? newResult = CombineImages(Result, frame, !discordCapture, canRetry, out bool retry);
            if (retry)
            {
                frame.Dispose();
                return (false, true);
            }

            previousScreenshot?.Dispose();
            previousScreenshot = frame;
            if (newResult != null)
            {
                Result?.Dispose();
                Result = newResult;
                if (Options.StitchRows)
                {
                    stitchedImageEnds.Add(newResult.Height);
                }
            }

            return (quietViewport, false);
        }

        private static unsafe int CompareRows(IntPtr first, IntPtr second, int count)
            => new ReadOnlySpan<byte>(first.ToPointer(), count).SequenceEqual(new ReadOnlySpan<byte>(second.ToPointer(), count)) ? 0 : 1;

        private Bitmap? CombineImages(Bitmap? result, Bitmap currentImage, bool allowGuessedOverlap, bool canRetry, out bool retry)
        {
            retry = false;
            if (result == null)
            {
                Bitmap? first = currentImage.Copy();
                status = first == null ? ScrollingCaptureStatus.Failed : ScrollingCaptureStatus.Successful;
                return first;
            }

            // Both buffers are addressed with the result's stride. A differently sized frame cannot be stitched.
            if (currentImage.Width != result.Width || currentImage.Height > result.Height ||
                currentImage.RowBytes != result.RowBytes)
            {
                ScrollTrace.Write($"frame incompatible frame={currentImage.Width}x{currentImage.Height} result={result.Width}x{result.Height}");
                status = ScrollingCaptureStatus.PartiallySuccessful;

                return null;
            }

            int matchCount = 0;
            int matchIndex = 0;
            int matchLimit = currentImage.Height / 2;

            int ignoreSideOffset = Math.Max(50, currentImage.Width / 20);
            ignoreSideOffset = Math.Min(ignoreSideOffset, currentImage.Width / 3);

            Rectangle rect = new Rectangle(ignoreSideOffset, result.Height - currentImage.Height, currentImage.Width - ignoreSideOffset * 2, currentImage.Height);

            int stride = result.RowBytes;
            const int pixelSize = 4;
            IntPtr resultScan0 = result.GetPixels() + pixelSize * ignoreSideOffset;
            IntPtr currentImageScan0 = currentImage.GetPixels() + pixelSize * ignoreSideOffset;
            int compareLength = pixelSize * rect.Width;

            int ignoreBottomOffsetMax = currentImage.Height / 3;
            int ignoreBottomOffset = Math.Max(50, currentImage.Height / 10);

            if (Options.AutoIgnoreBottomEdge)
            {
                IntPtr resultScan0Last = resultScan0 + (result.Height - 1) * stride;
                IntPtr currentImageScan0Last = currentImageScan0 + (currentImage.Height - 1) * stride;

                for (int i = 0; i <= ignoreBottomOffsetMax; i++)
                {
                    if (CompareRows(resultScan0Last - i * stride, currentImageScan0Last - i * stride, compareLength) != 0)
                    {
                        ignoreBottomOffset += i;
                        break;
                    }
                }

                ignoreBottomOffset = Math.Max(ignoreBottomOffset, bestIgnoreBottomOffset);
            }

            ignoreBottomOffset = Math.Min(ignoreBottomOffset, ignoreBottomOffsetMax);

            int rectBottom = rect.Bottom - ignoreBottomOffset - 1;

            for (int currentImageY = currentImage.Height - 1; currentImageY >= 0 && matchCount < matchLimit; currentImageY--)
            {
                int currentMatchCount = 0;

                for (int y = 0; currentImageY - y >= 0 && currentMatchCount < matchLimit; y++)
                {
                    if (CompareRows(resultScan0 + ((rectBottom - y) * stride), currentImageScan0 + ((currentImageY - y) * stride), compareLength) == 0)
                    {
                        currentMatchCount++;
                    }
                    else
                    {
                        break;
                    }
                }

                if (currentMatchCount > matchCount)
                {
                    matchCount = currentMatchCount;
                    matchIndex = currentImageY;
                }
            }

            if (matchCount == 0 && !allowGuessedOverlap &&
                ScrollingOverlap.FindMovingBandOffset(result, currentImage, ignoreBottomOffset) is > 0 and var offset)
            {
                matchCount = 1;
                matchIndex = currentImage.Height - ignoreBottomOffset - offset - 1;
                ScrollTrace.Write($"matched moving band offset={offset}");
            }

            if (matchCount == 0 && canRetry)
            {
                ScrollTrace.Write($"frame overlap missing; retrying before scroll");
                retry = true;
                return null;
            }

            bool bestGuess = false;

            if (allowGuessedOverlap && matchCount == 0 && bestMatchCount > 0)
            {
                matchCount = bestMatchCount;
                matchIndex = bestMatchIndex;
                ignoreBottomOffset = bestIgnoreBottomOffset;
                bestGuess = true;
            }

            if (matchCount > 0)
            {
                int matchHeight = currentImage.Height - matchIndex - 1;

                if (matchHeight > ignoreBottomOffset)
                {
                    if (matchCount > bestMatchCount)
                    {
                        bestMatchCount = matchCount;
                        bestMatchIndex = matchIndex;
                        bestIgnoreBottomOffset = ignoreBottomOffset;
                    }

                    Bitmap newResult = NativeCapture.CreateBitmap(result.Width, result.Height - ignoreBottomOffset + matchHeight);

                    if (newResult.GetPixels() == 0)
                    {
                        ScrollTrace.Write($"stitch allocation failed width={newResult.Width} resultHeight={result.Height}");
                        newResult.Dispose();
                        status = ScrollingCaptureStatus.PartiallySuccessful;
                        return null;
                    }

                    using (SKCanvas g = new(newResult))
                    using (SKPaint paint = new() { BlendMode = SKBlendMode.Src })
                    {
                        g.DrawBitmap(result, SKRect.Create(0, 0, result.Width, result.Height - ignoreBottomOffset),
                            SKRect.Create(0, 0, result.Width, result.Height - ignoreBottomOffset), paint);
                        g.DrawBitmap(currentImage, SKRect.Create(0, matchIndex + 1, currentImage.Width, matchHeight),
                            SKRect.Create(0, result.Height - ignoreBottomOffset, currentImage.Width, matchHeight), paint);
                    }

                    if (bestGuess)
                    {
                        ScrollTrace.Write($"used guessed overlap after retry resultHeight={newResult.Height}");
                        MissedOverlap = true;
                        status = ScrollingCaptureStatus.PartiallySuccessful;
                    }
                    else if (status != ScrollingCaptureStatus.PartiallySuccessful)
                    {
                        status = ScrollingCaptureStatus.Successful;
                    }

                    return newResult;
                }
            }

            if (matchCount == 0)
            {
                ScrollTrace.Write($"frame overlap missing after retry resultHeight={result.Height}");
                MissedOverlap = true;
                status = ScrollingCaptureStatus.PartiallySuccessful;
            }

            return null;
        }
    }
}
