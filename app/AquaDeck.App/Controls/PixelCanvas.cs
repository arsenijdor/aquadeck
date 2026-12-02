using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AquaDeck.Core.Drawing;

namespace AquaDeck.App.Controls;

/// <summary>
/// Полотно креатора: кадр плати (1 біт, XBM) збільшений цілим числом, з сіткою й
/// «цибулинним» шаром попереднього кадру. Миша віддається в піксельних координатах —
/// усе інше рахує модель.
/// </summary>
public sealed class PixelCanvas : FrameworkElement
{
    public static readonly DependencyProperty FrameProperty = DependencyProperty.Register(
        nameof(Frame), typeof(byte[]), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnImageChanged));

    public static readonly DependencyProperty OnionProperty = DependencyProperty.Register(
        nameof(Onion), typeof(byte[]), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnImageChanged));

    /// <summary>Лічильник правок: масив кадру той самий об'єкт, тому одного Frame мало.</summary>
    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender, OnImageChanged));

    public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register(
        nameof(Zoom), typeof(int), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ShowGridProperty = DependencyProperty.Register(
        nameof(ShowGrid), typeof(bool), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Рамка виділення (у пікселях кадру). Порожня — не малюємо.</summary>
    public static readonly DependencyProperty SelectionProperty = DependencyProperty.Register(
        nameof(Selection), typeof(Rect), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(Rect.Empty, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Лічильник переходів між кадрами: зміна запускає коротку анімацію появи.</summary>
    public static readonly DependencyProperty SwitchTokenProperty = DependencyProperty.Register(
        nameof(SwitchToken), typeof(int), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.None, OnSwitchTokenChanged));

    /// <summary>Звідки «в'їжджає» кадр: +1 справа, −1 зліва.</summary>
    public static readonly DependencyProperty SwitchShiftProperty = DependencyProperty.Register(
        nameof(SwitchShift), typeof(double), typeof(PixelCanvas),
        new FrameworkPropertyMetadata(1.0));

    private readonly WriteableBitmap _bitmap = new(
        MonoCanvas.Width, MonoCanvas.Height, 96, 96, PixelFormats.Bgra32, null);

    private readonly WriteableBitmap _onion = new(
        MonoCanvas.Width, MonoCanvas.Height, 96, 96, PixelFormats.Bgra32, null);

    private readonly byte[] _scratch = new byte[MonoCanvas.Width * MonoCanvas.Height * 4];
    private bool _pressed;

    public PixelCanvas()
    {
        Cursor = Cursors.Pen;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        Focusable = true;
        FocusVisualStyle = null;
    }

    public byte[]? Frame
    {
        get => (byte[]?)GetValue(FrameProperty);
        set => SetValue(FrameProperty, value);
    }

    public byte[]? Onion
    {
        get => (byte[]?)GetValue(OnionProperty);
        set => SetValue(OnionProperty, value);
    }

    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public int Zoom
    {
        get => (int)GetValue(ZoomProperty);
        set => SetValue(ZoomProperty, value);
    }

    public bool ShowGrid
    {
        get => (bool)GetValue(ShowGridProperty);
        set => SetValue(ShowGridProperty, value);
    }

    public Rect Selection
    {
        get => (Rect)GetValue(SelectionProperty);
        set => SetValue(SelectionProperty, value);
    }

    public int SwitchToken
    {
        get => (int)GetValue(SwitchTokenProperty);
        set => SetValue(SwitchTokenProperty, value);
    }

    public double SwitchShift
    {
        get => (double)GetValue(SwitchShiftProperty);
        set => SetValue(SwitchShiftProperty, value);
    }

    public event Action<int, int, MouseButton>? PixelPressed;
    public event Action<int, int>? PixelMoved;
    public event Action<int, int>? PixelReleased;

    protected override Size MeasureOverride(Size availableSize) =>
        new(MonoCanvas.Width * (double)Zoom, MonoCanvas.Height * (double)Zoom);

    protected override void OnRender(DrawingContext context)
    {
        double zoom = Zoom;
        var area = new Rect(0, 0, MonoCanvas.Width * zoom, MonoCanvas.Height * zoom);

        // полотно: завжди чорне, навіть поки кадр не прив'язаний
        context.DrawRectangle(Brushes.Black, null, area);

        byte[]? onion = Onion;
        if (onion is not null)
        {
            Paint(_onion, onion, 0x40);
            context.DrawImage(_onion, area);
        }

        byte[]? frame = Frame;
        if (frame is not null)
        {
            Paint(_bitmap, frame, 0xFF);
            context.DrawImage(_bitmap, area);
        }

        if (!ShowGrid)
        {
            DrawSelection(context, zoom);
            return;
        }

        // спершу сітка по 8 пікселях (вона завжди), потім поверх — піксельна, коли зум великий.
        // На 8x і більше вона має бути помітна, інакше по ній неможливо попасти олівцем.
        var blockPen = new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)), 1);
        var pixelPen = new Pen(new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)), 1);
        blockPen.Freeze();
        pixelPen.Freeze();

        for (int x = 0; x <= MonoCanvas.Width; x += 8)
        {
            double px = Math.Round(x * zoom) + 0.5;
            context.DrawLine(blockPen, new Point(px, 0), new Point(px, area.Height));
        }

        for (int y = 0; y <= MonoCanvas.Height; y += 8)
        {
            double py = Math.Round(y * zoom) + 0.5;
            context.DrawLine(blockPen, new Point(0, py), new Point(area.Width, py));
        }

        if (zoom < 8)
        {
            DrawSelection(context, zoom);
            return;
        }

        for (int x = 0; x <= MonoCanvas.Width; x++)
        {
            if (x % 8 == 0) continue;
            double px = Math.Round(x * zoom) + 0.5;
            context.DrawLine(pixelPen, new Point(px, 0), new Point(px, area.Height));
        }

        for (int y = 0; y <= MonoCanvas.Height; y++)
        {
            if (y % 8 == 0) continue;
            double py = Math.Round(y * zoom) + 0.5;
            context.DrawLine(pixelPen, new Point(0, py), new Point(area.Width, py));
        }

        DrawSelection(context, zoom);
    }

    /// <summary>Рамка виділення: штриховка всередині плюс пунктирний контур.</summary>
    private void DrawSelection(DrawingContext context, double zoom)
    {
        Rect selection = Selection;
        if (selection.IsEmpty) return;

        var selRect = new Rect(
            selection.X * zoom, selection.Y * zoom,
            Math.Max(1, selection.Width) * zoom, Math.Max(1, selection.Height) * zoom);

        var dashed = new Pen(Brushes.White, 1)
        {
            DashStyle = new DashStyle(new double[] { 4, 3 }, 0),
        };

        // штриховка всередині рамки: видно навіть там, де полотно вже біле
        var hatchBrush = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0xFF, 0xFF));
        var hatchPen = new Pen(hatchBrush, 1);
        double step = Math.Max(4, zoom);

        context.PushClip(new RectangleGeometry(selRect));
        for (double x0 = selRect.Left - selRect.Height; x0 < selRect.Right; x0 += step)
        {
            context.DrawLine(hatchPen,
                new Point(x0, selRect.Bottom),
                new Point(x0 + selRect.Height, selRect.Top));
        }
        context.Pop();

        context.DrawRectangle(null, dashed, selRect);
    }

    /// <summary>1-бітний кадр → Bgra32-картинка; shade — 0xFF біле, інакше сірий для «цибулини».</summary>
    private void Paint(WriteableBitmap bitmap, byte[] frame, byte shade)
    {
        int stride = MonoCanvas.Stride;
        for (int y = 0; y < MonoCanvas.Height; y++)
        {
            int rowBit = y * stride;
            int rowPixel = y * MonoCanvas.Width * 4;
            for (int x = 0; x < MonoCanvas.Width; x++)
            {
                bool on = (frame[rowBit + (x >> 3)] & (1 << (x & 7))) != 0;
                byte value = on ? shade : (byte)0;
                int i = rowPixel + x * 4;
                _scratch[i] = value;
                _scratch[i + 1] = value;
                _scratch[i + 2] = value;
                _scratch[i + 3] = 0xFF;
            }
        }

        bitmap.WritePixels(new Int32Rect(0, 0, MonoCanvas.Width, MonoCanvas.Height),
            _scratch, MonoCanvas.Width * 4, 0);
    }

    private static void OnImageChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((PixelCanvas)d).InvalidateVisual();

    private static void OnSwitchTokenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((PixelCanvas)d).PlaySwitchAnimation();

    /// <summary>
    /// Коротка поява кадру: легкий зсув із боку переходу плюс проявлення.
    /// Без цього зміна кадру на 128x64 непомітна — усе чорне, різниця в кількох пікселях.
    /// </summary>
    private void PlaySwitchAnimation()
    {
        if (RenderTransform is not TranslateTransform shift)
        {
            shift = new TranslateTransform();
            RenderTransform = shift;
        }

        var fade = new DoubleAnimation(0.35, 1, TimeSpan.FromMilliseconds(150))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        };
        BeginAnimation(OpacityProperty, fade);

        var slide = new DoubleAnimation(SwitchShift * 12, 0, TimeSpan.FromMilliseconds(170))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    // ---------- миша ----------

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        _pressed = true;
        CaptureMouse();
        (int x, int y) = ToPixel(e.GetPosition(this));
        PixelPressed?.Invoke(x, y, MouseButton.Left);
        e.Handled = true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        _pressed = true;
        CaptureMouse();
        (int x, int y) = ToPixel(e.GetPosition(this));
        PixelPressed?.Invoke(x, y, MouseButton.Right);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        (int x, int y) = ToPixel(e.GetPosition(this));
        PixelMoved?.Invoke(x, y);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        (int x, int y) = ToPixel(e.GetPosition(this));
        Finish(x, y);
        e.Handled = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        (int x, int y) = ToPixel(e.GetPosition(this));
        Finish(x, y);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        PixelReleased?.Invoke(-1, -1);
    }

    private void Finish(int x, int y)
    {
        if (!_pressed) return;
        _pressed = false;
        if (IsMouseCaptured) ReleaseMouseCapture();
        PixelReleased?.Invoke(x, y);
    }

    /// <summary>Координати миші → піксель кадру (з обмеженням у межі полотна).</summary>
    public (int X, int Y) ToPixel(Point point)
    {
        int zoom = Math.Max(1, Zoom);
        int x = (int)Math.Floor(point.X / zoom);
        int y = (int)Math.Floor(point.Y / zoom);
        return (Math.Clamp(x, 0, MonoCanvas.Width - 1), Math.Clamp(y, 0, MonoCanvas.Height - 1));
    }
}
