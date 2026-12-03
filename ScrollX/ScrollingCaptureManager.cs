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

        private Bitmap? previousScreenshot;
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

            if (!keepResult && Result != null)
            {
                Result.Dispose();
                Result = null;
            }
        }

        public async Task<ScrollingCaptureStatus> StartCapture(CapturePicker.Selection selection)
        {
            if (IsCapturing)
            {
                return status;
            }

            using CancellationTokenSource stop = new();
            captureStop = stop;
            CancellationToken token = stop.Token;
            status = ScrollingCaptureStatus.Cancelled;
            bestMatchCount = 0;
            bestMatchIndex = 0;
            bestIgnoreBottomOffset = 0;
            Reset();

            ScrollingCaptureRegionWindow? regionWindow = null;
            try
            {
                using CaptureStopInput stopInput = new(selection.Window, StopCapture);
                NativeCapture.Activate(selection.Window);
                if (Options.ScrollMethod == ScrollMethod.MouseWheel && NativeCapture.IsForeground(selection.Window))
                {
                    NativeCapture.MoveCursor(selection.Cursor);
                }

                if (Options.ShowRegion)
                {
                    regionWindow = new ScrollingCaptureRegionWindow(selection.Bounds);
                    regionWindow.Show();
                }

                await Task.Delay(Options.StartDelay, token);
                bool scrollToTop = Options.AutoScrollTop;
                DiscordScrollEnd? discordEnd = Options.ScrollMethod == ScrollMethod.MouseWheel
                    ? DiscordScrollEnd.TryCreate(selection.Window)
                    : null;
                ScrollTrace.Write($"capture begin method={Options.ScrollMethod} region={selection.Bounds.Width}x{selection.Bounds.Height} delay={Options.ScrollDelay} discordProbe={discordEnd != null}");
                int attempt = 0;

                while (!token.IsCancellationRequested)
                {
                    if (!NativeCapture.Exists(selection.Window))
                    {
                        return Result == null ? ScrollingCaptureStatus.Failed : ScrollingCaptureStatus.PartiallySuccessful;
                    }

                    if (!CanCapture(selection))
                    {
                        ScrollTrace.Write($"capture paused foreground={NativeCapture.IsForeground(selection.Window)}");
                        discordEnd?.Reset();
                        await Task.Delay(Options.ScrollDelay, token);
                        continue;
                    }

                    if (scrollToTop)
                    {
                        scrollToTop = false;
                        NativeCapture.PressKey(0x24); // Home
                        NativeCapture.SendScroll(NativeCapture.WindowAt(selection.Cursor, selection.Window), 6); // SB_TOP
                    }
                    else
                    {
                        Point? scrollPoint = GetScrollPoint(selection);
                        bool nativeAtBottom = false;
                        if (scrollPoint is { } point)
                        {
                            nativeAtBottom = NativeCapture.IsAtScrollBottom(NativeCapture.WindowAt(point, selection.Window)) == true;
                        }
                        else
                        {
                            ScrollTrace.Write($"pointer outside capture target before frame");
                            discordEnd?.Reset();
                        }

                        Bitmap frame = NativeCapture.Capture(selection.Bounds);
                        if (token.IsCancellationRequested || !CanCapture(selection))
                        {
                            frame.Dispose();
                            discordEnd?.Reset();
                            continue;
                        }

                        bool measureViewport = discordEnd != null || ScrollTrace.Enabled;
                        bool quietViewport = await Task.Run(() => ProcessFrame(frame, measureViewport));
                        if (!token.IsCancellationRequested && CanCapture(selection) &&
                            GetScrollPoint(selection) is { } next)
                        {
                            bool atBottom = nativeAtBottom || discordEnd?.ShouldStop(next, quietViewport && next == scrollPoint) == true;
                            if (atBottom && next == scrollPoint && Result != null)
                            {
                                ScrollTrace.Write($"capture stopped automatically attempt={attempt} resultHeight={Result.Height}");
                                break;
                            }

                            Scroll(selection, next);
                            discordEnd?.WheelSent();
                            ScrollTrace.Write($"scroll sent attempt={++attempt} observedWheelEvents={stopInput.ObservedWheelEvents} resultHeight={Result?.Height ?? 0} stopCandidate={atBottom} samePoint={next == scrollPoint}");
                        }
                        else
                        {
                            discordEnd?.Reset();
                            ScrollTrace.Write($"scroll skipped cancelled={token.IsCancellationRequested}");
                        }
                    }

                    await Task.Delay(Options.ScrollDelay, token);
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

        private static bool CanCapture(CapturePicker.Selection selection) =>
            NativeCapture.IsForeground(selection.Window) && NativeCapture.DesktopBounds.Contains(selection.Bounds);

        private Point? GetScrollPoint(CapturePicker.Selection selection)
        {
            if (Options.ScrollMethod != ScrollMethod.MouseWheel)
            {
                return selection.Cursor;
            }

            // The wheel follows the pointer, even when another app is in the foreground.
            return NativeCapture.TryGetCursor(out Point point) && selection.Bounds.Contains(point) &&
                NativeCapture.IsPointOver(selection.Window, point) ? point : null;
        }

        private void Scroll(CapturePicker.Selection selection, Point scrollPoint)
        {
            switch (Options.ScrollMethod)
            {
                case ScrollMethod.MouseWheel:
                    NativeCapture.SendWheel(-120 * Options.ScrollAmount);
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
                        NativeCapture.SendScroll(scrollWindow, 1); // SB_LINEDOWN
                    }
                    break;
            }
        }

        // Owns the frame even when it cannot contribute rows. The next distinct frame can still be stitched.
        private bool ProcessFrame(Bitmap frame, bool measureViewport)
        {
            bool quietViewport = false;
            if (previousScreenshot is { } previous && previous.Info == frame.Info)
            {
                if (previous.GetPixelSpan().SequenceEqual(frame.GetPixelSpan()))
                {
                    ScrollTrace.Write($"frame unchanged");
                    frame.Dispose();
                    return true;
                }

                quietViewport = measureViewport && ViewportDifference.Compare(previous, frame).IsQuiet;
            }

            previousScreenshot?.Dispose();
            previousScreenshot = frame;

            Bitmap? newResult = CombineImages(Result, frame);
            if (newResult != null)
            {
                Result?.Dispose();
                Result = newResult;
            }

            return quietViewport;
        }

        private static unsafe int CompareRows(IntPtr first, IntPtr second, int count)
            => new ReadOnlySpan<byte>(first.ToPointer(), count).SequenceEqual(new ReadOnlySpan<byte>(second.ToPointer(), count)) ? 0 : 1;

        private Bitmap? CombineImages(Bitmap? result, Bitmap currentImage)
        {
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

            bool bestGuess = false;

            if (matchCount == 0 && bestMatchCount > 0)
            {
                matchCount = bestMatchCount;
                matchIndex = bestMatchIndex;
                ignoreBottomOffset = bestIgnoreBottomOffset;
                bestGuess = true;
            }

            if (matchCount > 0)
            {
                int matchHeight = currentImage.Height - matchIndex - 1;

                if (matchHeight > 0)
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
                status = ScrollingCaptureStatus.PartiallySuccessful;
            }

            return null;
        }
    }
}
