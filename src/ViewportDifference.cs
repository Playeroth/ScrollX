using SkiaSharp;
using System;

namespace ScrollX;

internal readonly record struct ViewportDifference(int BodyChanges, int EdgeChanges)
{
    private const int Columns = 32;
    private const int Rows = 48;
    private const int EdgeWidth = 12;

    // A caret or small animation may change a few sampled pixels with no movement.
    internal bool IsQuiet => BodyChanges <= 4 && EdgeChanges <= 4;

    internal static ViewportDifference Compare(SKBitmap previous, SKBitmap current)
    {
        int bodyChanges = 0, edgeChanges = 0;
        int edgeWidth = Math.Min(EdgeWidth, current.Width);
        for (int row = 0; row < Rows; row++)
        {
            int y = (int)((long)row * current.Height / Rows);
            for (int column = 0; column < Columns; column++)
            {
                int x = (int)((long)column * current.Width / Columns);
                if (previous.GetPixel(x, y) != current.GetPixel(x, y))
                {
                    bodyChanges++;
                }
            }

            for (int x = current.Width - edgeWidth; x < current.Width; x++)
            {
                if (previous.GetPixel(x, y) != current.GetPixel(x, y))
                {
                    edgeChanges++;
                }
            }
        }

        ScrollTrace.Write($"frame bodyChanges={bodyChanges}/{Columns * Rows} edgeChanges={edgeChanges}/{edgeWidth * Rows}");
        return new ViewportDifference(bodyChanges, edgeChanges);
    }
}
