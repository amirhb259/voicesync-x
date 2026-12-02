using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using VoiceSyncX.App.Interop;
using VoiceSyncX.Core.Pipeline;
using VoiceSyncX.Core.Settings;

namespace VoiceSyncX.App.Views;

public sealed class OverlayLine
{
    /// <summary>Identity used to keep existing lines (and their containers) when the board changes.</summary>
    public string Key { get; init; } = "";
    public string Text { get; init; } = "";
    public string Tag { get; init; } = "";
    public string Original { get; init; } = "";
    public Visibility TagVisibility => string.IsNullOrEmpty(Tag) ? Visibility.Collapsed : Visibility.Visible;
    public Visibility OriginalVisibility => string.IsNullOrEmpty(Original) ? Visibility.Collapsed : Visibility.Visible;
    public double DetailFontSize { get; init; }
    public double TagFontSize { get; init; }
}

/// <summary>
/// Transparent, click-through, non-activating, topmost subtitle window. It is a normal desktop
/// window composed by DWM, so it shows over borderless/windowed games without touching them.
/// </summary>
public partial class OverlayWindow : Window
{
    private readonly ObservableCollection<OverlayLine> _lines = new();
    private readonly DispatcherTimer _topmostTimer;
    private OverlaySettings _settings = new();
    private IntPtr _hwnd;
    private bool _editMode;
    private bool _shown;

    public OverlayWindow()
    {
        InitializeComponent();
        Lines.ItemsSource = _lines;
        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => Reposition();
        // Moving to a monitor with another scale factor resizes the window: position again afterwards.
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Reposition);
        _topmostTimer = new DispatcherTimer(TimeSpan.FromSeconds(1.5), DispatcherPriority.Background, (_, _) => EnsureTopmost(), Dispatcher);
        MouseLeftButtonDown += OnMouseDown;
    }

    /// <summary>Raised after the user dragged the overlay in edit mode.</summary>
    public event Action<OverlayAnchor, int, int, int>? PositionEdited;

    public bool IsEditMode => _editMode;

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        NativeMethods.MakeClickThroughToolWindow(_hwnd, clickThrough: true);
        ApplyCaptureExclusion();
    }

    public void ApplySettings(OverlaySettings s)
    {
        _settings = s.Clone();
        FontFamily = new FontFamily(string.IsNullOrWhiteSpace(s.FontFamily) ? "Segoe UI" : s.FontFamily);
        FontSize = s.FontSize;
        FontWeight = s.Bold ? FontWeights.SemiBold : FontWeights.Normal;
        Foreground = new SolidColorBrush(ParseColor(s.TextColor, Colors.White)) { Opacity = s.TextOpacity };
        BackgroundBrush.Color = ParseColor(s.BackgroundColor, Color.FromRgb(12, 13, 15));
        BackgroundBrush.Opacity = s.BackgroundOpacity;
        Lines.MaxWidth = s.MaxWidth;
        ApplyCaptureExclusion();
        Reposition();
    }

    public void ShowSubtitles(IReadOnlyList<Subtitle> subtitles)
    {
        var desired = subtitles.Select(s =>
        {
            string tag = _settings.ShowLanguageTag ? $"{s.SourceLanguage.ToUpperInvariant()} → {s.TargetLanguage.ToUpperInvariant()}" : "";
            string original = _settings.ShowOriginal ? s.Original : "";
            return new OverlayLine
            {
                Key = $"{s.Id}|{s.Text}|{tag}|{original}|{_settings.FontSize}",
                Text = s.Text,
                Tag = tag,
                Original = original,
                DetailFontSize = Math.Max(10, _settings.FontSize * 0.55),
                TagFontSize = Math.Max(10, _settings.FontSize * 0.5),
            };
        }).ToList();
        SyncLines(desired);

        if (_lines.Count > 0 || _editMode) FadeIn();
        else FadeOut();
    }

    /// <summary>
    /// Updates the visible lines in place: unchanged lines keep their containers (no re-animation),
    /// only new lines are inserted and slide in.
    /// </summary>
    private void SyncLines(List<OverlayLine> desired)
    {
        var keys = desired.Select(d => d.Key).ToHashSet();
        for (int i = _lines.Count - 1; i >= 0; i--)
            if (!keys.Contains(_lines[i].Key)) _lines.RemoveAt(i);
        for (int i = 0; i < desired.Count; i++)
        {
            if (i < _lines.Count && _lines[i].Key == desired[i].Key) continue;
            int j = -1;
            for (int k = i + 1; k < _lines.Count; k++)
                if (_lines[k].Key == desired[i].Key) { j = k; break; }
            if (j >= 0) _lines.Move(j, i);
            else _lines.Insert(i, desired[i]);
        }
        while (_lines.Count > desired.Count) _lines.RemoveAt(_lines.Count - 1);
    }

    public void ShowPreview()
    {
        var now = DateTimeOffset.Now;
        ShowSubtitles(new[]
        {
            new Subtitle(0, "Achtung, zwei Gegner hinter dem roten Container!", "Watch out, two enemies behind the red container!", "en", "de", "Preview", TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, TimeSpan.Zero, now),
        });
    }

    public void SetEditMode(bool enabled)
    {
        _editMode = enabled;
        EditHint.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        Root.BorderBrush = enabled ? new SolidColorBrush(Color.FromRgb(0x5E, 0xC8, 0xA8)) : null;
        Root.BorderThickness = enabled ? new Thickness(1.5) : new Thickness(0);
        if (_hwnd != IntPtr.Zero) NativeMethods.MakeClickThroughToolWindow(_hwnd, clickThrough: !enabled);
        Cursor = enabled ? Cursors.SizeAll : null;
        if (enabled)
        {
            if (_lines.Count == 0) ShowPreview();
            FadeIn();
        }
        else if (_lines.Count == 0) FadeOut();
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!_editMode) return;
        try { DragMove(); } catch (InvalidOperationException) { return; }
        SaveDraggedPosition();
    }

    private void SaveDraggedPosition()
    {
        if (_hwnd == IntPtr.Zero || !NativeMethods.GetWindowRect(_hwnd, out var r)) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var center = new System.Drawing.Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
        int index = Array.FindIndex(screens, sc => sc.Bounds.Contains(center));
        if (index < 0) index = 0;
        var b = screens[index].Bounds;

        // Pick the anchor nearest to where the user dropped it so it stays put when text grows.
        bool top = center.Y < b.Top + b.Height / 2;
        double rel = (center.X - b.Left) / (double)b.Width;
        OverlayAnchor anchor;
        int ox, oy;
        if (rel < 1 / 3.0) { anchor = top ? OverlayAnchor.TopLeft : OverlayAnchor.BottomLeft; ox = r.Left - b.Left; }
        else if (rel > 2 / 3.0) { anchor = top ? OverlayAnchor.TopRight : OverlayAnchor.BottomRight; ox = b.Right - r.Right; }
        else { anchor = top ? OverlayAnchor.TopCenter : OverlayAnchor.BottomCenter; ox = center.X - (b.Left + b.Width / 2); }
        oy = top ? r.Top - b.Top : b.Bottom - r.Bottom;

        bool isPrimary = screens[index].Primary;
        _settings.Anchor = anchor;
        _settings.OffsetX = ox;
        _settings.OffsetY = oy;
        _settings.Monitor = isPrimary ? -1 : index;
        PositionEdited?.Invoke(anchor, ox, oy, _settings.Monitor);
    }

    public void Reposition()
    {
        if (_hwnd == IntPtr.Zero || ActualWidth <= 0) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        var screen = _settings.Monitor >= 0 && _settings.Monitor < screens.Length ? screens[_settings.Monitor] : System.Windows.Forms.Screen.PrimaryScreen ?? screens[0];
        var b = screen.Bounds; // physical pixels (per-monitor DPI aware)

        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX);
        int h = (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY);
        int ox = _settings.OffsetX, oy = _settings.OffsetY;

        int x = _settings.Anchor switch
        {
            OverlayAnchor.TopLeft or OverlayAnchor.BottomLeft => b.Left + ox,
            OverlayAnchor.TopRight or OverlayAnchor.BottomRight => b.Right - w - ox,
            _ => b.Left + (b.Width - w) / 2 + ox,
        };
        int y = _settings.Anchor is OverlayAnchor.TopLeft or OverlayAnchor.TopCenter or OverlayAnchor.TopRight
            ? b.Top + oy
            : b.Bottom - h - oy;

        x = Math.Clamp(x, b.Left, Math.Max(b.Left, b.Right - w));
        y = Math.Clamp(y, b.Top, Math.Max(b.Top, b.Bottom - h));
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, x, y, 0, 0,
            NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    private void EnsureTopmost()
    {
        if (_hwnd == IntPtr.Zero || !_shown) return;
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_NOOWNERZORDER);
    }

    private void ApplyCaptureExclusion()
    {
        if (_hwnd == IntPtr.Zero) return;
        NativeMethods.SetWindowDisplayAffinity(_hwnd, _settings.HideFromScreenCapture ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
    }

    private void FadeIn()
    {
        if (!IsVisible) Show();
        _shown = true;
        _topmostTimer.Start();
        Root.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(120)));
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Reposition);
        EnsureTopmost();
    }

    private void FadeOut()
    {
        if (!_shown) return;
        _shown = false;
        _topmostTimer.Stop();
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(220));
        anim.Completed += (_, _) =>
        {
            if (_shown) return;
            _lines.Clear();
            Hide(); // fully hidden: no topmost layered window left over the game
        };
        Root.BeginAnimation(OpacityProperty, anim);
    }

    private static Color ParseColor(string? text, Color fallback)
    {
        try { return (Color)ColorConverter.ConvertFromString(text ?? "")!; }
        catch { return fallback; }
    }
}
