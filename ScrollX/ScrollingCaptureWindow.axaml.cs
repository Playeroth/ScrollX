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

#nullable enable

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using AvaloniaBitmap = Avalonia.Media.Imaging.Bitmap;
using DrawingBitmap = SkiaSharp.SKBitmap;

namespace ScrollX;

public partial class ScrollingCaptureWindow : Window
{
    private static readonly Cursor PanCursor = new(StandardCursorType.SizeAll);

    private readonly ScrollingCaptureManager _capture = new(ScrollingCaptureOptions.Load());
    private readonly CancellationTokenSource _selectionCancellation = new();
    private AvaloniaBitmap? _previewBitmap;
    private bool _captureOperation;
    private bool _outputOperation;
    private bool _closeRequested;
    private bool _isPanning;
    private Point _panStart;
    private Vector _panStartOffset;

    public ScrollingCaptureWindow()
    {
        InitializeComponent();
        ScrollMethodInput.ItemsSource = new[]
        {
            Localization.Strings.ScrollMethod_MouseWheel,
            Localization.Strings.ScrollMethod_DownArrow,
            Localization.Strings.ScrollMethod_PageDown,
            Localization.Strings.ScrollMethod_ScrollMessage
        };
        Closing += OnClosing;
        Closed += OnClosed;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_captureOperation || _outputOperation)
        {
            _closeRequested = true;
            e.Cancel = true;
            _selectionCancellation.Cancel();
            _capture.StopCapture();
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _previewBitmap?.Dispose();
        _capture.Dispose();
        _selectionCancellation.Dispose();
    }

    private async Task SelectWindowAsync()
    {
        _captureOperation = true;
        OptionsOverlay.IsVisible = false;
        SetCaptureControlsEnabled(false);
        WindowState = Avalonia.Controls.WindowState.Minimized;

        try
        {
            await Task.Delay(250, _selectionCancellation.Token);

            if (await CapturePicker.SelectAsync(_selectionCancellation.Token) is { } selection)
            {
                await CaptureSelectedWindowAsync(selection);
            }
            else
            {
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Selection_cancelled;
            }
        }
        catch (OperationCanceledException) when (_closeRequested)
        {
        }
        catch (Exception ex)
        {
            SetStatus(ScrollingCaptureStatus.Failed);
            StatusText.Text = ex.Message;
        }
        finally
        {
            _captureOperation = false;
            if (_closeRequested)
            {
                Close();
            }
            else
            {
                SetCaptureControlsEnabled(true);
                RestoreAndActivate();
            }
        }
    }

    private async Task CaptureSelectedWindowAsync(CapturePicker.Selection selection)
    {
        ResultSizeText.Text = string.Empty;
        ResetPreview();
        StatusText.Text = $"{Localization.Strings.ScrollingCaptureWindow_Capturing} {Localization.Strings.ScrollingCaptureWindow_Stop_hint}";
        StatusIcon.Glyph = CaptureIcon.Loading;
        StatusIcon.Foreground = Brushes.DodgerBlue;

        try
        {
            SetStatus(await _capture.StartCapture(selection));
        }
        finally
        {
            if (!_closeRequested)
            {
                LoadImage(_capture.Result);
            }
        }
    }

    private void SetCaptureControlsEnabled(bool enabled)
    {
        CaptureButton.IsEnabled = enabled;
        OptionsButton.IsEnabled = enabled;
        SaveButton.IsEnabled = enabled && _capture.Result != null;
        CopyButton.IsEnabled = enabled && _previewBitmap != null;
    }

    private void SetStatus(ScrollingCaptureStatus status)
    {
        switch (status)
        {
            case ScrollingCaptureStatus.Failed:

                StatusIcon.Glyph = CaptureIcon.Failure;
                StatusIcon.Foreground = Brushes.IndianRed;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_failed;
                break;
            case ScrollingCaptureStatus.PartiallySuccessful:

                StatusIcon.Glyph = CaptureIcon.Warning;
                StatusIcon.Foreground = Brushes.Goldenrod;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_partially_successful;
                break;
            case ScrollingCaptureStatus.Successful:

                StatusIcon.Glyph = CaptureIcon.Success;
                StatusIcon.Foreground = Brushes.MediumSeaGreen;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_successful;
                break;
            case ScrollingCaptureStatus.Cancelled:
                StatusIcon.Glyph = CaptureIcon.Ready;
                StatusIcon.Foreground = Brushes.LightGray;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_cancelled;
                break;
        }
    }

    private void LoadImage(DrawingBitmap? bitmap)
    {
        if (bitmap == null)
        {
            return;
        }

        using MemoryStream stream = new();
        EncodePng(bitmap, stream);
        stream.Position = 0;

        AvaloniaBitmap preview = new(stream);
        _previewBitmap?.Dispose();
        _previewBitmap = preview;
        PreviewImage.Source = preview;
        PreviewScrollViewer.Offset = default;
        EmptyState.IsVisible = false;
        ResultSizeText.Text = $"{bitmap.Width}x{bitmap.Height}";
    }

    private void ResetPreview()
    {
        PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        EmptyState.IsVisible = true;
        SaveButton.IsEnabled = false;
        CopyButton.IsEnabled = false;
    }

    private void RestoreAndActivate()
    {
        WindowState = Avalonia.Controls.WindowState.Normal;

        if (!IsVisible)
        {
            Show();
        }

        Activate();
    }

    private static void EncodePng(DrawingBitmap bitmap, Stream stream)
    {
        using SKImage image = SKImage.FromBitmap(bitmap);
        using SKData? data = image.Encode(SKEncodedImageFormat.Png, 100);
        if (data == null)
        {
            throw new IOException(Localization.Strings.ScrollingCaptureWindow_Encoding_failed);
        }

        data.SaveTo(stream);
    }

    private async Task OutputAsync(Func<DrawingBitmap, Task> output)
    {
        if (_capture.Result is not { } result || _captureOperation || _outputOperation)
        {
            return;
        }

        _outputOperation = true;
        SetCaptureControlsEnabled(false);
        try
        {
            await output(result);
        }
        catch (Exception ex)
        {
            StatusIcon.Glyph = CaptureIcon.Failure;
            StatusIcon.Foreground = Brushes.IndianRed;
            StatusText.Text = ex.Message;
        }
        finally
        {
            _outputOperation = false;
            if (_closeRequested)
            {
                Close();
            }
            else
            {
                SetCaptureControlsEnabled(true);
            }
        }
    }

    private async Task SaveResultAsync(DrawingBitmap result)
    {
        using IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Localization.Strings.ScrollingCaptureWindow_Save_png,
            SuggestedFileName = $"ScrollX-{DateTime.Now:yyyy-MM-dd-HHmmss}.png",
            DefaultExtension = "png",
            FileTypeChoices = [FilePickerFileTypes.ImagePng],
            ShowOverwritePrompt = true
        });

        if (file == null)
        {
            return;
        }

        using MemoryStream png = new();
        EncodePng(result, png);
        png.Position = 0;

        await using (Stream stream = await file.OpenWriteAsync())
        {
            stream.SetLength(0);
            await png.CopyToAsync(stream);
        }

        StatusIcon.Glyph = CaptureIcon.Success;
        StatusIcon.Foreground = Brushes.MediumSeaGreen;
        StatusText.Text = string.Format(Localization.Strings.ScrollingCaptureWindow_Saved, file.Name);
    }

    private async Task CopyResultAsync(DrawingBitmap _)
    {
        if (Clipboard is { } clipboard && _previewBitmap is { } bitmap)
        {
            await clipboard.SetBitmapAsync(bitmap);
            await clipboard.FlushAsync();
            StatusIcon.Glyph = CaptureIcon.Success;
            StatusIcon.Foreground = Brushes.MediumSeaGreen;
            StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Copied;
        }
    }

    private async void OnCaptureClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!_captureOperation && !_outputOperation)
        {
            await SelectWindowAsync();
        }
    }

    private async void OnSaveClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await OutputAsync(SaveResultAsync);

    private async void OnCopyClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await OutputAsync(CopyResultAsync);

    private void OnOptionsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        LoadOptions();
        OptionsOverlay.IsVisible = true;
    }

    private void OnCancelOptionsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        OptionsOverlay.IsVisible = false;
    }

    private void OnSaveOptionsClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        ScrollingCaptureOptions options = _capture.Options;
        options.StartDelay = Value(StartDelayInput);
        options.AutoScrollTop = AutoScrollTopInput.IsChecked == true;
        options.ScrollDelay = Value(ScrollDelayInput);
        options.ScrollMethod = (ScrollMethod)Math.Max(0, ScrollMethodInput.SelectedIndex);
        options.ScrollAmount = Value(ScrollAmountInput);
        options.ShowRegion = ShowRegionInput.IsChecked == true;
        options.AutoIgnoreBottomEdge = AutoIgnoreBottomEdgeInput.IsChecked == true;
        OptionsOverlay.IsVisible = false;

        try
        {
            options.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusIcon.Glyph = CaptureIcon.Failure;
            StatusIcon.Foreground = Brushes.IndianRed;
            StatusText.Text = ex.Message;
        }
    }

    private void LoadOptions()
    {
        ScrollingCaptureOptions options = _capture.Options;
        StartDelayInput.Value = options.StartDelay;
        AutoScrollTopInput.IsChecked = options.AutoScrollTop;
        ScrollDelayInput.Value = options.ScrollDelay;
        ScrollMethodInput.SelectedIndex = (int)options.ScrollMethod;
        ScrollAmountInput.Value = options.ScrollAmount;
        ShowRegionInput.IsChecked = options.ShowRegion;
        AutoIgnoreBottomEdgeInput.IsChecked = options.AutoIgnoreBottomEdge;
        UpdateScrollAmountVisibility();
    }

    private void OnScrollMethodChanged(object? sender, SelectionChangedEventArgs e) => UpdateScrollAmountVisibility();

    private void UpdateScrollAmountVisibility()
    {
        bool isVisible = (ScrollMethod)ScrollMethodInput.SelectedIndex != ScrollMethod.PageDown;
        ScrollAmountLabel.IsVisible = isVisible;
        ScrollAmountInput.IsVisible = isVisible;
        ScrollAmountHint.IsVisible = isVisible;
    }

    private static int Value(NumericUpDown input) => (int)(input.Value ?? 0);

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (PreviewImage.Source == null || !e.GetCurrentPoint(PreviewImage).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPanning = true;
        _panStart = e.GetPosition(PreviewScrollViewer);
        _panStartOffset = PreviewScrollViewer.Offset;
        PreviewImage.Cursor = PanCursor;
        e.Pointer.Capture(PreviewImage);
        e.Handled = true;
    }

    private void OnPreviewPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning || e.Pointer.Captured != PreviewImage)
        {
            return;
        }

        Point position = e.GetPosition(PreviewScrollViewer);
        Vector delta = position - _panStart;
        PreviewScrollViewer.Offset = new Vector(
            _panStartOffset.X - delta.X,
            _panStartOffset.Y - delta.Y);
        e.Handled = true;
    }

    private void OnPreviewPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.Pointer.Captured == PreviewImage)
        {
            e.Pointer.Capture(null);
        }

        EndPanning();
    }

    private void OnPreviewPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndPanning();

    private void EndPanning()
    {
        _isPanning = false;
        PreviewImage.Cursor = null;
    }
}
