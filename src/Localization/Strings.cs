using System.Resources;

namespace ScrollX.Localization;

internal static class Strings
{
    private static readonly ResourceManager Resources = new("ScrollX.Localization.Strings", typeof(Strings).Assembly);

    public static string ScrollMethod_DownArrow => Resources.GetString(nameof(ScrollMethod_DownArrow))!;
    public static string ScrollMethod_MouseWheel => Resources.GetString(nameof(ScrollMethod_MouseWheel))!;
    public static string ScrollMethod_PageDown => Resources.GetString(nameof(ScrollMethod_PageDown))!;
    public static string ScrollMethod_ScrollMessage => Resources.GetString(nameof(ScrollMethod_ScrollMessage))!;
    public static string ScrollingCaptureWindow_Auto_ignore_bottom_edge => Resources.GetString(nameof(ScrollingCaptureWindow_Auto_ignore_bottom_edge))!;
    public static string ScrollingCaptureWindow_Auto_ignore_bottom_edge_tooltip => Resources.GetString(nameof(ScrollingCaptureWindow_Auto_ignore_bottom_edge_tooltip))!;
    public static string ScrollingCaptureWindow_Automatically_scroll_to_top => Resources.GetString(nameof(ScrollingCaptureWindow_Automatically_scroll_to_top))!;
    public static string ScrollingCaptureWindow_Automatically_scroll_to_top_tooltip => Resources.GetString(nameof(ScrollingCaptureWindow_Automatically_scroll_to_top_tooltip))!;
    public static string ScrollingCaptureWindow_Cancel => Resources.GetString(nameof(ScrollingCaptureWindow_Cancel))!;
    public static string ScrollingCaptureWindow_Capture => Resources.GetString(nameof(ScrollingCaptureWindow_Capture))!;
    public static string ScrollingCaptureWindow_Capture_cancelled => Resources.GetString(nameof(ScrollingCaptureWindow_Capture_cancelled))!;
    public static string ScrollingCaptureWindow_Capture_failed => Resources.GetString(nameof(ScrollingCaptureWindow_Capture_failed))!;
    public static string ScrollingCaptureWindow_Capture_overlap_missing => Resources.GetString(nameof(ScrollingCaptureWindow_Capture_overlap_missing))!;
    public static string ScrollingCaptureWindow_Capture_partially_successful => Resources.GetString(nameof(ScrollingCaptureWindow_Capture_partially_successful))!;
    public static string ScrollingCaptureWindow_Capture_successful => Resources.GetString(nameof(ScrollingCaptureWindow_Capture_successful))!;
    public static string ScrollingCaptureWindow_Build => Resources.GetString(nameof(ScrollingCaptureWindow_Build))!;
    public static string ScrollingCaptureWindow_Capturing => Resources.GetString(nameof(ScrollingCaptureWindow_Capturing))!;
    public static string ScrollingCaptureWindow_Copied => Resources.GetString(nameof(ScrollingCaptureWindow_Copied))!;
    public static string ScrollingCaptureWindow_Copy => Resources.GetString(nameof(ScrollingCaptureWindow_Copy))!;
    public static string ScrollingCaptureWindow_Discord_forum_capture => Resources.GetString(nameof(ScrollingCaptureWindow_Discord_forum_capture))!;
    public static string ScrollingCaptureWindow_Encoding_failed => Resources.GetString(nameof(ScrollingCaptureWindow_Encoding_failed))!;
    public static string ScrollingCaptureWindow_Forum_grid_not_found => Resources.GetString(nameof(ScrollingCaptureWindow_Forum_grid_not_found))!;
    public static string ScrollingCaptureWindow_Forum_output_hint => Resources.GetString(nameof(ScrollingCaptureWindow_Forum_output_hint))!;
    public static string ScrollingCaptureWindow_Forum_region_hint => Resources.GetString(nameof(ScrollingCaptureWindow_Forum_region_hint))!;
    public static string ScrollingCaptureWindow_Help => Resources.GetString(nameof(ScrollingCaptureWindow_Help))!;
    public static string ScrollingCaptureWindow_Captures_per_column => Resources.GetString(nameof(ScrollingCaptureWindow_Captures_per_column))!;
    public static string ScrollingCaptureWindow_Milliseconds => Resources.GetString(nameof(ScrollingCaptureWindow_Milliseconds))!;
    public static string ScrollingCaptureWindow_OK => Resources.GetString(nameof(ScrollingCaptureWindow_OK))!;
    public static string ScrollingCaptureWindow_Options => Resources.GetString(nameof(ScrollingCaptureWindow_Options))!;
    public static string ScrollingCaptureWindow_Options_heading => Resources.GetString(nameof(ScrollingCaptureWindow_Options_heading))!;
    public static string ScrollingCaptureWindow_Picker_hint => Resources.GetString(nameof(ScrollingCaptureWindow_Picker_hint))!;
    public static string ScrollingCaptureWindow_Ready => Resources.GetString(nameof(ScrollingCaptureWindow_Ready))!;
    public static string ScrollingCaptureWindow_Save_png => Resources.GetString(nameof(ScrollingCaptureWindow_Save_png))!;
    public static string ScrollingCaptureWindow_Saved => Resources.GetString(nameof(ScrollingCaptureWindow_Saved))!;
    public static string ScrollingCaptureWindow_Scroll_amount => Resources.GetString(nameof(ScrollingCaptureWindow_Scroll_amount))!;
    public static string ScrollingCaptureWindow_Scroll_delay => Resources.GetString(nameof(ScrollingCaptureWindow_Scroll_delay))!;
    public static string ScrollingCaptureWindow_Scroll_method => Resources.GetString(nameof(ScrollingCaptureWindow_Scroll_method))!;
    public static string ScrollingCaptureWindow_Select_scrollable_window => Resources.GetString(nameof(ScrollingCaptureWindow_Select_scrollable_window))!;
    public static string ScrollingCaptureWindow_Selection_cancelled => Resources.GetString(nameof(ScrollingCaptureWindow_Selection_cancelled))!;
    public static string ScrollingCaptureWindow_Show_capture_region => Resources.GetString(nameof(ScrollingCaptureWindow_Show_capture_region))!;
    public static string ScrollingCaptureWindow_Start_delay => Resources.GetString(nameof(ScrollingCaptureWindow_Start_delay))!;
    public static string ScrollingCaptureWindow_Stitch_columns => Resources.GetString(nameof(ScrollingCaptureWindow_Stitch_columns))!;
    public static string ScrollingCaptureWindow_Stitch_rows_failed => Resources.GetString(nameof(ScrollingCaptureWindow_Stitch_rows_failed))!;
    public static string ScrollingCaptureWindow_Stop_hint => Resources.GetString(nameof(ScrollingCaptureWindow_Stop_hint))!;
    public static string ScrollingCaptureWindow_Stopping_capture => Resources.GetString(nameof(ScrollingCaptureWindow_Stopping_capture))!;
    public static string ScrollingCaptureWindow_Times => Resources.GetString(nameof(ScrollingCaptureWindow_Times))!;
    public static string ScrollingCaptureWindow_Title => Resources.GetString(nameof(ScrollingCaptureWindow_Title))!;
}
