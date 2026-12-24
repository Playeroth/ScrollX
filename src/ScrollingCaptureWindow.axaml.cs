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
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using SkiaSharp;
using System;
using System.IO;
using System.Reflection;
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
    private bool _isCropping;
    private string _statusTextBeforeCrop = string.Empty;
    private bool _statusIconVisibleBeforeCrop = true;
    private bool _isPanning;
    private Point _panStart;
    private Vector _panStartOffset;
    private double _previewZoom = 1;

    public ScrollingCaptureWindow()
    {
        InitializeComponent();
        string? informationalVersion = typeof(ScrollingCaptureWindow).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        int revisionSeparator = informationalVersion?.LastIndexOf('+') ?? -1;
        string buildId = revisionSeparator >= 0 && informationalVersion!.Length - revisionSeparator > 8
            ? informationalVersion.Substring(revisionSeparator + 1, 8)
            : typeof(ScrollingCaptureWindow).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        BuildVersionText.Text = string.Format(Localization.Strings.ScrollingCaptureWindow_Build, buildId);
        ScrollAmountInput.Maximum = ScrollingCaptureOptions.MaxScrollAmount;
        ImagesPerColumnInput.Maximum = ScrollingCaptureOptions.ImagesPerColumnLimit;
        PreviewScrollViewer.AddHandler(PointerWheelChangedEvent, OnPreviewPointerWheelChanged, RoutingStrategies.Tunnel);
        PreviewCropOverlay.SelectionChanged += OnCropSelectionChanged;
        KeyDown += OnWindowKeyDown;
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
        Hide();

        try
        {
            // Let the compositor remove the window before the picker takes its desktop snapshot.
            await Task.Delay(32, _selectionCancellation.Token);

            bool forumMode = _capture.Options.DiscordForumCapture;
            CapturePicker.Selection? selection = await CapturePicker.SelectAsync(_selectionCancellation.Token,
                hint: forumMode ? Localization.Strings.ScrollingCaptureWindow_Forum_output_hint : null);
            if (selection is { } captureArea)
            {
                if (!forumMode)
                {
                    await CaptureSelectedWindowAsync(captureArea);
                    return;
                }

                await Task.Delay(32, _selectionCancellation.Token);
                if (await CapturePicker.SelectAsync(_selectionCancellation.Token, captureArea,
                    Localization.Strings.ScrollingCaptureWindow_Forum_region_hint) is { } forumArea)
                {
                    // Keep the second picker's HUD out of the whole-window snapshot.
                    await Task.Delay(32, _selectionCancellation.Token);
                    await CaptureSelectedWindowAsync(captureArea, forumArea.Bounds);
                    return;
                }
            }

            StatusIcon.IsVisible = true;
            StatusIcon.Glyph = CaptureIcon.Ready;
            StatusIcon.Foreground = Brushes.LightGray;
            StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Selection_cancelled;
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

    private async Task CaptureSelectedWindowAsync(CapturePicker.Selection selection, System.Drawing.Rectangle? forumBounds = null)
    {
        ResultSizeText.Text = string.Empty;
        ResetPreview();
        StatusText.Text = $"{Localization.Strings.ScrollingCaptureWindow_Capturing} {Localization.Strings.ScrollingCaptureWindow_Stop_hint}";
        StatusIcon.IsVisible = true;
        StatusIcon.Glyph = CaptureIcon.Loading;
        StatusIcon.Foreground = Brushes.DodgerBlue;

        try
        {
            SetStatus(await _capture.StartCapture(selection, forumBounds));
            if (!_closeRequested && _capture.Options.StitchRows &&
                !await Task.Run(_capture.TryArrangeResultInColumns))
            {
                StatusIcon.IsVisible = true;
                StatusIcon.Glyph = CaptureIcon.Warning;
                StatusIcon.Foreground = Brushes.Goldenrod;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Stitch_rows_failed;
            }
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
        CaptureButton.IsEnabled = enabled && !_isCropping;
        OptionsButton.IsEnabled = enabled && !_isCropping;
        SaveButton.IsEnabled = enabled && !_isCropping && _capture.Result != null;
        CopyButton.IsEnabled = enabled && !_isCropping && _previewBitmap != null;
        CropButton.IsEnabled = enabled && !_isCropping && _capture.Result != null;
    }

    private void SetStatus(ScrollingCaptureStatus status)
    {
        switch (status)
        {
            case ScrollingCaptureStatus.Failed:
                StatusIcon.IsVisible = true;
                StatusIcon.Glyph = CaptureIcon.Failure;
                StatusIcon.Foreground = Brushes.IndianRed;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_failed;
                break;
            case ScrollingCaptureStatus.PartiallySuccessful:
                StatusIcon.IsVisible = true;
                StatusIcon.Glyph = CaptureIcon.Warning;
                StatusIcon.Foreground = Brushes.Goldenrod;
                StatusText.Text = _capture.MissedOverlap
                    ? Localization.Strings.ScrollingCaptureWindow_Capture_overlap_missing
                    : Localization.Strings.ScrollingCaptureWindow_Capture_partially_successful;
                break;
            case ScrollingCaptureStatus.Successful:
                StatusIcon.IsVisible = false;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_successful;
                break;
            case ScrollingCaptureStatus.Cancelled:
                StatusIcon.IsVisible = true;
                StatusIcon.Glyph = CaptureIcon.Ready;
                StatusIcon.Foreground = Brushes.LightGray;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Capture_cancelled;
                break;
            case ScrollingCaptureStatus.ForumGridNotFound:
                StatusIcon.IsVisible = true;
                StatusIcon.Glyph = CaptureIcon.Warning;
                StatusIcon.Foreground = Brushes.Goldenrod;
                StatusText.Text = Localization.Strings.ScrollingCaptureWindow_Forum_grid_not_found;
                break;
        }
    }

    private void LoadImage(DrawingBitmap? bitmap)
    {
        if (bitmap == null)
        {
            return;
        }

        // Use the BGRA pixels directly, including transparent areas in the grid.
        AvaloniaBitmap preview = new(
            Avalonia.Platform.PixelFormat.Bgra8888,
            bitmap.AlphaType == SKAlphaType.Opaque ? Avalonia.Platform.AlphaFormat.Opaque : Avalonia.Platform.AlphaFormat.Premul,
            bitmap.GetPixels(),
            new PixelSize(bitmap.Width, bitmap.Height),
            new Vector(96, 96),
            bitmap.RowBytes);
        _previewBitmap?.Dispose();
        _previewBitmap = preview;
        SetPreviewZoom(preview, 1);
        PreviewImage.Source = preview;
        PreviewScrollViewer.Offset = default;
        EmptyState.IsVisible = false;
        ResultSizeText.Text = $"{bitmap.Width}x{bitmap.Height}";
    }

    private void ResetPreview()
    {
        if (_isCropping)
        {
            ExitCropMode();
        }

        PreviewImage.Source = null;
        PreviewImage.ClearValue(WidthProperty);
        PreviewImage.ClearValue(HeightProperty);
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        EmptyState.IsVisible = true;
        SaveButton.IsEnabled = false;
        CopyButton.IsEnabled = false;
        CropButton.IsEnabled = false;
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
            StatusIcon.IsVisible = true;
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

        StatusIcon.IsVisible = false;
        StatusText.Text = string.Format(Localization.Strings.ScrollingCaptureWindow_Saved, file.Name);
    }

    private async Task CopyResultAsync(DrawingBitmap _)
    {
        if (Clipboard is { } clipboard && _previewBitmap is { } bitmap)
        {
            await clipboard.SetBitmapAsync(bitmap);
            await clipboard.FlushAsync();
            StatusIcon.IsVisible = false;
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

    private void OnCropClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_captureOperation || _outputOperation || _capture.Result is not { } result)
        {
            return;
        }

        _statusTextBeforeCrop = StatusText.Text ?? string.Empty;
        _statusIconVisibleBeforeCrop = StatusIcon.IsVisible;
        _isCropping = true;
        CropButton.IsVisible = false;
        CropActionPanel.IsVisible = true;
        SetCaptureControlsEnabled(true);
        StatusIcon.IsVisible = false;
        PreviewCropOverlay.Begin(result.Width, result.Height, _previewZoom);
    }

    private void OnApplyCropClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!_isCropping || _capture.Result is not { } source)
        {
            return;
        }

        SKRectI bounds = PreviewCropOverlay.Selection;
        if (bounds.Left <= 0 && bounds.Top <= 0 &&
            bounds.Right >= source.Width && bounds.Bottom >= source.Height)
        {
            ExitCropMode();
            ResultSizeText.Text = $"{source.Width}x{source.Height}";
            StatusText.Text = _statusTextBeforeCrop;
            StatusIcon.IsVisible = _statusIconVisibleBeforeCrop;
            return;
        }

        PreviewImage.Source = null;
        _previewBitmap?.Dispose();
        _previewBitmap = null;
        bool changed = _capture.CropResult(bounds);
        ExitCropMode();
        if (_capture.Result is { } current)
        {
            LoadImage(current);
            if (changed)
            {
                StatusIcon.IsVisible = false;
                StatusText.Text = $"Cropped to {current.Width}x{current.Height}";
            }
            else
            {
                StatusText.Text = _statusTextBeforeCrop;
                StatusIcon.IsVisible = _statusIconVisibleBeforeCrop;
            }
        }
    }

    private void OnCancelCropClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (!_isCropping)
        {
            return;
        }

        ExitCropMode();
        if (_capture.Result is { } current)
        {
            ResultSizeText.Text = $"{current.Width}x{current.Height}";
        }

        StatusText.Text = _statusTextBeforeCrop;
        StatusIcon.IsVisible = _statusIconVisibleBeforeCrop;
    }

    private void ExitCropMode()
    {
        _isCropping = false;
        PreviewCropOverlay.End();
        CropButton.IsVisible = true;
        CropActionPanel.IsVisible = false;
        SetCaptureControlsEnabled(true);
    }

    private void OnCropSelectionChanged(SKRectI selection)
    {
        if (!_isCropping)
        {
            return;
        }

        ResultSizeText.Text = $"{selection.Width}x{selection.Height}";
        StatusText.Text = "Drag edges or corners to resize, drag inside to move, Enter to apply, Esc to cancel";
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (!_isCropping || OptionsOverlay.IsVisible)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            OnApplyCropClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            OnCancelCropClick(sender, e);
            e.Handled = true;
        }
    }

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
        options.ScrollAmount = (int)Math.Clamp(ScrollAmountInput.Value ?? options.ScrollAmount, 1, ScrollingCaptureOptions.MaxScrollAmount);
        options.ShowRegion = ShowRegionInput.IsChecked == true;
        options.AutoIgnoreBottomEdge = AutoIgnoreBottomEdgeInput.IsChecked == true;
        options.StitchRows = StitchRowsInput.IsChecked == true;
        options.DiscordForumCapture = DiscordForumCaptureInput.IsChecked == true;
        options.ImagesPerColumn = (int)Math.Clamp(ImagesPerColumnInput.Value ?? options.ImagesPerColumn, 1, ScrollingCaptureOptions.ImagesPerColumnLimit);
        OptionsOverlay.IsVisible = false;

        try
        {
            options.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusIcon.IsVisible = true;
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
        StitchRowsInput.IsChecked = options.StitchRows;
        DiscordForumCaptureInput.IsChecked = options.DiscordForumCapture;
        ImagesPerColumnInput.Value = options.ImagesPerColumn;
        UpdateColumnSettingsVisibility();
        UpdateScrollAmountVisibility();
    }

    private void OnColumnSettingsVisibilityChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        UpdateColumnSettingsVisibility();

    private void UpdateColumnSettingsVisibility() =>
        ImagesPerColumnPanel.IsVisible = StitchRowsInput.IsChecked == true || DiscordForumCaptureInput.IsChecked == true;

    private void OnScrollMethodChanged(object? sender, SelectionChangedEventArgs e) => UpdateScrollAmountVisibility();

    private void UpdateScrollAmountVisibility()
    {
        bool isVisible = (ScrollMethod)ScrollMethodInput.SelectedIndex != ScrollMethod.PageDown;
        ScrollAmountLabel.IsVisible = isVisible;
        ScrollAmountInput.IsVisible = isVisible;
        ScrollAmountHint.IsVisible = isVisible;
    }

    private static int Value(NumericUpDown input) => (int)(input.Value ?? 0);

    private void OnPreviewPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (_previewBitmap is not { } bitmap || !e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Delta.Y == 0)
        {
            return;
        }

        e.Handled = true;
        Size viewport = PreviewScrollViewer.Viewport;
        double fit = Math.Min(viewport.Width / bitmap.Size.Width, viewport.Height / bitmap.Size.Height);
        double minimum = fit > 0 ? Math.Min(0.1, fit) : 0.1;
        double zoom = Math.Clamp(_previewZoom * Math.Pow(1.2, e.Delta.Y), minimum, 8);
        if (zoom == _previewZoom)
        {
            return;
        }

        Point point = e.GetPosition(PreviewImage);
        Point anchor = new(Math.Clamp(point.X, 0, PreviewImage.Bounds.Width),
            Math.Clamp(point.Y, 0, PreviewImage.Bounds.Height));
        Point? before = PreviewImage.TranslatePoint(anchor, PreviewScrollViewer);
        double ratio = zoom / _previewZoom;
        SetPreviewZoom(bitmap, zoom);
        UpdateLayout();

        if (before is { } previous && PreviewImage.TranslatePoint(new Point(anchor.X * ratio, anchor.Y * ratio),
            PreviewScrollViewer) is { } current)
        {
            PreviewScrollViewer.Offset += current - previous;
        }

        if (_isPanning)
        {
            _panStart = e.GetPosition(PreviewScrollViewer);
            _panStartOffset = PreviewScrollViewer.Offset;
        }
    }

    private void SetPreviewZoom(AvaloniaBitmap bitmap, double zoom)
    {
        _previewZoom = zoom;
        PreviewImage.Width = bitmap.Size.Width * zoom;
        PreviewImage.Height = bitmap.Size.Height * zoom;
        PreviewCropOverlay.UpdateZoom(zoom);
    }

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_isCropping || PreviewImage.Source == null || !e.GetCurrentPoint(PreviewImage).Properties.IsLeftButtonPressed)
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
