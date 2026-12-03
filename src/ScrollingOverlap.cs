using SkiaSharp;
using System;
using System.Runtime.InteropServices;

namespace ScrollX;

internal static class ScrollingOverlap
{
    private const int BandWidth = 64;
    private const int RowStep = 3;
    private const int MinimumMatches = 12;

    internal static int FindMovingBandOffset(SKBitmap result, SKBitmap frame, int bottomMargin)
    {
        int height = frame.Height;
        int maximumOffset = height - bottomMargin - MinimumMatches * RowStep;
        if (maximumOffset < 1)
        {
            return 0;
        }

        var scores = new int[maximumOffset + 1];
        var previousRows = new ulong[height];
        var currentRows = new ulong[height];
        int stride = frame.RowBytes / sizeof(uint);
        ReadOnlySpan<uint> previousPixels = MemoryMarshal.Cast<byte, uint>(result.GetPixelSpan());
        ReadOnlySpan<uint> currentPixels = MemoryMarshal.Cast<byte, uint>(frame.GetPixelSpan());
        int previousTop = (result.Height - height) * stride;
        int sideMargin = Math.Min(frame.Width / 10, BandWidth);

        for (int left = sideMargin; left < frame.Width - sideMargin; left += BandWidth)
        {
            int width = Math.Min(BandWidth, frame.Width - sideMargin - left);
            for (int row = 0; row < height; row++)
            {
                int start = row * stride + left;
                previousRows[row] = Fingerprint(previousPixels.Slice(previousTop + start, width));
                currentRows[row] = Fingerprint(currentPixels.Slice(start, width));
            }

            for (int offset = 1; offset <= maximumOffset; offset++)
            {
                int matching = 0, compared = 0;
                for (int row = 0; row < height - bottomMargin - offset; row += RowStep)
                {
                    ulong current = currentRows[row];
                    // Uniform rows and rows matching at zero shift cannot establish movement.
                    if (current == 0 || current == previousRows[row])
                    {
                        continue;
                    }

                    compared++;
                    if (current == previousRows[row + offset])
                    {
                        matching++;
                    }
                }

                if (matching >= MinimumMatches && matching >= compared - compared / 5)
                {
                    scores[offset] += matching;
                }
            }
        }

        int best = 0, runnerUp = 0;
        for (int offset = 1; offset < scores.Length; offset++)
        {
            if (scores[offset] > scores[best])
            {
                runnerUp = scores[best];
                best = offset;
            }
            else
            {
                runnerUp = Math.Max(runnerUp, scores[offset]);
            }
        }

        // Repeated patterns can match at multiple offsets. Require a clearly stronger alignment.
        return (long)runnerUp * 5 < (long)scores[best] * 4 ? best : 0;
    }

    private static ulong Fingerprint(ReadOnlySpan<uint> pixels)
    {
        ulong hash = 14695981039346656037;
        uint variation = 0;
        foreach (uint pixel in pixels)
        {
            hash = unchecked((hash ^ pixel) * 1099511628211);
            variation |= pixel ^ pixels[0];
        }

        return variation == 0 ? 0 : hash;
    }
}
