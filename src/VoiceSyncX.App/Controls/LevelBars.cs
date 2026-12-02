using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace VoiceSyncX.App.Controls;

/// <summary>
/// Scrolling history of the real speech probability (newest on the right). Draws a few rounded bars
/// in OnRender; a 30 fps timer runs only while <see cref="IsLive"/> is set or bars are still settling,
/// so the control costs nothing while translation is off.
/// </summary>
public sealed class LevelBars : FrameworkElement
{
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(
        nameof(Level), typeof(double), typeof(LevelBars), new PropertyMetadata(0.0, (d, e) => ((LevelBars)d).OnLevel((double)e.NewValue)));

    public static readonly DependencyProperty IsLiveProperty = DependencyProperty.Register(
        nameof(IsLive), typeof(bool), typeof(LevelBars), new PropertyMetadata(false, (d, _) => ((LevelBars)d).Kick()));

    public static readonly DependencyProperty BarBrushProperty = DependencyProperty.Register(
        nameof(BarBrush), typeof(Brush), typeof(LevelBars), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IdleBrushProperty = DependencyProperty.Register(
        nameof(IdleBrush), typeof(Brush), typeof(LevelBars), new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BarCountProperty = DependencyProperty.Register(
        nameof(BarCount), typeof(int), typeof(LevelBars), new FrameworkPropertyMetadata(14, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((LevelBars)d).Resize()));

    private readonly DispatcherTimer _timer;
    private double[] _target = new double[14];
    private double[] _shown = new double[14];

    public LevelBars()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Step();
        Unloaded += (_, _) => _timer.Stop();
        Loaded += (_, _) => Kick();
        IsHitTestVisible = false;
    }

    public double Level { get => (double)GetValue(LevelProperty); set => SetValue(LevelProperty, value); }
    public bool IsLive { get => (bool)GetValue(IsLiveProperty); set => SetValue(IsLiveProperty, value); }
    public Brush BarBrush { get => (Brush)GetValue(BarBrushProperty); set => SetValue(BarBrushProperty, value); }
    public Brush IdleBrush { get => (Brush)GetValue(IdleBrushProperty); set => SetValue(IdleBrushProperty, value); }
    public int BarCount { get => (int)GetValue(BarCountProperty); set => SetValue(BarCountProperty, value); }

    private void Resize()
    {
        int n = Math.Clamp(BarCount, 3, 64);
        _target = new double[n];
        _shown = new double[n];
    }

    private void OnLevel(double value)
    {
        if (!IsLive) return;
        // Shift history left, newest sample enters on the right.
        Array.Copy(_target, 1, _target, 0, _target.Length - 1);
        _target[^1] = Math.Clamp(double.IsFinite(value) ? value : 0, 0, 1);
        Kick();
    }

    private void Kick()
    {
        if (!IsLive) Array.Clear(_target);
        if (IsLoaded && !_timer.IsEnabled) _timer.Start();
        InvalidateVisual();
    }

    private void Step()
    {
        bool settled = true;
        for (int i = 0; i < _shown.Length; i++)
        {
            double d = _target[i] - _shown[i];
            _shown[i] += d * 0.35;
            if (Math.Abs(d) > 0.004) settled = false;
            else _shown[i] = _target[i];
        }
        InvalidateVisual();
        if (settled && !IsLive) _timer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        int n = _shown.Length;
        double w = ActualWidth, h = ActualHeight;
        if (n == 0 || w <= 0 || h <= 0) return;
        double gap = Math.Max(2, w / n * 0.42);
        double bw = (w - gap * (n - 1)) / n;
        double r = Math.Min(bw / 2, 1.5);
        var live = BarBrush;
        var idle = IdleBrush;
        for (int i = 0; i < n; i++)
        {
            // Very quiet bars stay at a 3 px "baseline" so the control reads as a meter even at rest.
            double v = _shown[i];
            double bh = Math.Max(3, v * h);
            double x = i * (bw + gap);
            double y = (h - bh) / 2;
            dc.DrawRoundedRectangle(v > 0.06 ? live : idle, null, new Rect(x, y, bw, bh), r, r);
        }
    }
}
