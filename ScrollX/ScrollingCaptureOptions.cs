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

using System;
using System.IO;
using System.Text.Json;

namespace ScrollX
{
    public class ScrollingCaptureOptions
    {
        private static readonly string SettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ScrollX", "settings.json");

        public const int ImagesPerColumnLimit = 100000;
        public const int MaxScrollAmount = NativeCapture.MaxWheelSteps;

        private int scrollAmount = 2;

        public int StartDelay { get; set; }
        public bool AutoScrollTop { get; set; } = false;
        public int ScrollDelay { get; set; } = 300;
        public ScrollMethod ScrollMethod { get; set; } = ScrollMethod.MouseWheel;
        public int ScrollAmount
        {
            get => scrollAmount;
            set => scrollAmount = Math.Clamp(value, 1, MaxScrollAmount);
        }
        public bool AutoIgnoreBottomEdge { get; set; } = true;
        public bool ShowRegion { get; set; } = true;
        public bool StitchRows { get; set; }
        public bool DiscordForumCapture { get; set; }
        public int ImagesPerColumn { get; set; } = 6;

        internal static ScrollingCaptureOptions Load()
        {
            try
            {
                ScrollingCaptureOptions options =
                    JsonSerializer.Deserialize<ScrollingCaptureOptions>(File.ReadAllText(SettingsFile)) ?? new();
                options.StartDelay = Math.Clamp(options.StartDelay, 0, 5000);
                options.ScrollDelay = Math.Clamp(options.ScrollDelay, 100, 5000);
                options.ImagesPerColumn = Math.Clamp(options.ImagesPerColumn, 1, ImagesPerColumnLimit);
                if (!Enum.IsDefined(options.ScrollMethod))
                {
                    options.ScrollMethod = ScrollMethod.MouseWheel;
                }

                return options;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return new ScrollingCaptureOptions();
            }
        }

        internal void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile)!);
            string temporaryFile = SettingsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryFile, JsonSerializer.Serialize(this));
                File.Move(temporaryFile, SettingsFile, overwrite: true);
            }
            finally
            {
                File.Delete(temporaryFile);
            }
        }
    }

    internal enum ScrollingCaptureStatus
    {
        Failed,
        PartiallySuccessful,
        Successful,
        Cancelled,
        ForumGridNotFound
    }

    public enum ScrollMethod
    {
        MouseWheel,
        DownArrow,
        PageDown,
        ScrollMessage
    }
}
