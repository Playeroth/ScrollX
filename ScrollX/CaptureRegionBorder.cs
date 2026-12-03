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

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ScrollX;

public sealed class CaptureRegionBorder : Control
{
    private static readonly IBrush Backdrop = new SolidColorBrush(Color.FromArgb(220, 20, 20, 20));

    private IBrush _accentBrush = Brushes.Goldenrod;

    public IBrush AccentBrush
    {
        get => _accentBrush;
        set
        {
            _accentBrush = value;
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        if (Bounds.Width <= 1 || Bounds.Height <= 1)
        {
            return;
        }

        double pixel = 1 / (TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        Rect border = new(pixel / 2, pixel / 2, Bounds.Width - pixel, Bounds.Height - pixel);
        context.DrawRectangle(null, new Pen(Backdrop, pixel, new DashStyle([5, 5], 0)), border);
        context.DrawRectangle(null, new Pen(_accentBrush, pixel, new DashStyle([5, 5], 5)), border);
    }
}
