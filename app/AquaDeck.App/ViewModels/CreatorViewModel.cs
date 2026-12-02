using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Localization;
using AquaDeck.Core.Catalog;
using AquaDeck.Core.Creator;
using AquaDeck.Core.Devices;
using AquaDeck.Core.Drawing;
using AquaDeck.Core.Net;

namespace AquaDeck.App.ViewModels;

public enum CreatorTool
{
    Pencil,
    Eraser,
    Line,
    Rect,
    Oval,
    Fill,
    Text,
}

/// <summary>
/// Креатор: полотно 128x64, кадри, інструменти, undo, збереження в каталог і відправлення
/// на плату. Малювання — у Core (PixelOps), тут лише стан інтерфейсу й команди.
/// </summary>
public sealed class CreatorViewModel : INotifyPropertyChanged
{
    private const int UndoDepth = 100;

    private readonly CreatorDocument _document = new();
    private readonly CatalogStore _catalog;
    private readonly List<CreatorDocument.Snapshot> _undo = new();
    private readonly List<CreatorDocument.Snapshot> _redo = new();
    private readonly DispatcherTimer _playTimer;

    private CreatorTool _tool = CreatorTool.Pencil;
    private int _brushSize = 1;
    private bool _dither;
    private int _zoom = 4;
    private bool _showGrid = true;
    private bool _showOnion;
    private bool _isPlaying;
    private int _playIndex;
    private int _revision;
    private int _fps = 30;
    private string _name = string.Empty;
    private string _status = string.Empty;
    private bool _statusFailed;

    // стан мазка
    private bool _strokeActive;
    private bool _strokeErase;
    private byte[]? _strokeBase;
    private int _lastX, _lastY, _startX, _startY;

    // стан тексту
    private byte[]? _textBase;
    private int _textX, _textY;
    private string _textLine = string.Empty;

    // виділення правою кнопкою: копія області в наступний кадр + «в руці» під стрілки
    private bool _selecting;
    private int _selStartX, _selStartY, _selEndX, _selEndY;
    private Rect _selectionRect = Rect.Empty;
    private byte[]? _spriteBits;
    private int _spriteW, _spriteH, _spriteX, _spriteY;
    private byte[]? _floatBase;
    private bool _floating;

    // генератор руху
    private int _motionDx = 2;
    private int _motionDy;
    private int _motionFrames = 12;
    private bool _motionBounce = true;
    private bool _motionTrail;

    // анімація переходу між кадрами
    private int _switchToken;
    private double _switchShift = 1;

    // вкладка правої панелі: 0 — пензлі, 1 — рух, 2 — кадри
    private int _tab;

    public CreatorViewModel(CatalogStore? catalog = null)
    {
        _catalog = catalog ?? new CatalogStore();
        Frames = new ObservableCollection<FrameThumbViewModel>();
        RebuildThumbs();

        UndoCommand = new RelayCommand(Undo);
        RedoCommand = new RelayCommand(Redo);
        AddFrameCommand = new RelayCommand(AddFrame);
        CopyFrameCommand = new RelayCommand(CopyFrame);
        DeleteFrameCommand = new RelayCommand(DeleteFrame);
        ClearFrameCommand = new RelayCommand(ClearFrame);
        SelectFrameCommand = new RelayCommand(parameter =>
        {
            if (parameter is FrameThumbViewModel thumb) SelectFrame(Frames.IndexOf(thumb));
            else if (parameter is int index) SelectFrame(index);
            else if (parameter is string text && int.TryParse(text, out int parsed)) SelectFrame(parsed);
        });
        PlayCommand = new RelayCommand(TogglePlay);
        ZoomInCommand = new RelayCommand(() => Zoom = Math.Min(10, Zoom + 1));
        ZoomOutCommand = new RelayCommand(() => Zoom = Math.Max(2, Zoom - 1));
        SlowerCommand = new RelayCommand(() => Fps -= 5);
        FasterCommand = new RelayCommand(() => Fps += 5);
        MoveLeftCommand = new RelayCommand(() => MoveActive(-1));
        MoveRightCommand = new RelayCommand(() => MoveActive(1));
        CopyNextCommand = new RelayCommand(CopyFloatingToNext);
        GenerateMotionCommand = new RelayCommand(GenerateMotion);
        MotionDxMinusCommand = new RelayCommand(() => MotionDx--);
        MotionDxPlusCommand = new RelayCommand(() => MotionDx++);
        MotionDyMinusCommand = new RelayCommand(() => MotionDy--);
        MotionDyPlusCommand = new RelayCommand(() => MotionDy++);
        MotionFramesMinusCommand = new RelayCommand(() => MotionFrames -= 2);
        MotionFramesPlusCommand = new RelayCommand(() => MotionFrames += 2);
        SaveCommand = new RelayCommand(async () => await SaveAsync());
        SendCommand = new RelayCommand(async () => await SendAsync());

        _playTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(1000.0 / _fps),
        };
        _playTimer.Tick += (_, _) => AdvancePlayback();

        Loc.I.PropertyChanged += (_, _) => RefreshTexts();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Каталог поповнився — головне вікно додає картку без перечитування файлів.</summary>
    public event Action<CatalogItem>? Saved;

    public ObservableCollection<FrameThumbViewModel> Frames { get; }

    public RelayCommand UndoCommand { get; }
    public RelayCommand RedoCommand { get; }
    public RelayCommand AddFrameCommand { get; }
    public RelayCommand CopyFrameCommand { get; }
    public RelayCommand DeleteFrameCommand { get; }
    public RelayCommand ClearFrameCommand { get; }
    public RelayCommand SelectFrameCommand { get; }
    public RelayCommand PlayCommand { get; }
    public RelayCommand ZoomInCommand { get; }
    public RelayCommand ZoomOutCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand SendCommand { get; }

    // ---------- полотно ----------

    /// <summary>Що показуємо: активний кадр або кадр, який зараз «грає».</summary>
    public byte[] CanvasFrame => _isPlaying
        ? _document.Frames[Math.Clamp(_playIndex, 0, _document.Count - 1)]
        : _document.Active;

    /// <summary>Попередній кадр тьмяним шаром — щоб бачити рух, не тримаючи в голові.</summary>
    public byte[]? OnionFrame => _showOnion && !_isPlaying && _document.ActiveIndex > 0
        ? _document.Frames[_document.ActiveIndex - 1]
        : null;

    public int Revision => _revision;

    public int Zoom
    {
        get => _zoom;
        set
        {
            if (_zoom == value) return;
            _zoom = value;
            Raise(nameof(Zoom));
        }
    }

    public bool ShowGrid
    {
        get => _showGrid;
        set
        {
            if (_showGrid == value) return;
            _showGrid = value;
            Raise(nameof(ShowGrid));
        }
    }

    public bool ShowOnion
    {
        get => _showOnion;
        set
        {
            if (_showOnion == value) return;
            _showOnion = value;
            Raise(nameof(ShowOnion));
            Raise(nameof(OnionFrame));
        }
    }

    // ---------- інструменти ----------

    public CreatorTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            EndText();
            CommitFloating();
            _tool = value;
            Raise(nameof(Tool));
            Raise(nameof(IsPencil));
            Raise(nameof(IsEraser));
            Raise(nameof(IsLine));
            Raise(nameof(IsRect));
            Raise(nameof(IsOval));
            Raise(nameof(IsFill));
            Raise(nameof(IsText));
            Raise(nameof(ToolHint));
        }
    }

    public bool IsPencil
    {
        get => _tool == CreatorTool.Pencil;
        set { if (value) Tool = CreatorTool.Pencil; }
    }

    public bool IsEraser
    {
        get => _tool == CreatorTool.Eraser;
        set { if (value) Tool = CreatorTool.Eraser; }
    }

    public bool IsLine
    {
        get => _tool == CreatorTool.Line;
        set { if (value) Tool = CreatorTool.Line; }
    }

    public bool IsRect
    {
        get => _tool == CreatorTool.Rect;
        set { if (value) Tool = CreatorTool.Rect; }
    }

    public bool IsOval
    {
        get => _tool == CreatorTool.Oval;
        set { if (value) Tool = CreatorTool.Oval; }
    }

    public bool IsFill
    {
        get => _tool == CreatorTool.Fill;
        set { if (value) Tool = CreatorTool.Fill; }
    }

    public bool IsText
    {
        get => _tool == CreatorTool.Text;
        set { if (value) Tool = CreatorTool.Text; }
    }

    public int BrushSize
    {
        get => _brushSize;
        set
        {
            int clamped = Math.Clamp(value, 1, 4);
            if (_brushSize == clamped) return;
            _brushSize = clamped;
            Raise(nameof(BrushSize));
            Raise(nameof(IsSize1));
            Raise(nameof(IsSize2));
            Raise(nameof(IsSize3));
            Raise(nameof(IsSize4));
        }
    }

    public bool Dither
    {
        get => _dither;
        set
        {
            if (_dither == value) return;
            _dither = value;
            Raise(nameof(Dither));
        }
    }

    public bool IsSize1
    {
        get => _brushSize == 1;
        set { if (value) BrushSize = 1; }
    }

    public bool IsSize2
    {
        get => _brushSize == 2;
        set { if (value) BrushSize = 2; }
    }

    public bool IsSize3
    {
        get => _brushSize == 3;
        set { if (value) BrushSize = 3; }
    }

    public bool IsSize4
    {
        get => _brushSize == 4;
        set { if (value) BrushSize = 4; }
    }

    public RelayCommand SlowerCommand { get; private set; } = null!;
    public RelayCommand FasterCommand { get; private set; } = null!;
    public RelayCommand MoveLeftCommand { get; private set; } = null!;
    public RelayCommand MoveRightCommand { get; private set; } = null!;
    public RelayCommand CopyNextCommand { get; private set; } = null!;
    public RelayCommand GenerateMotionCommand { get; private set; } = null!;
    public RelayCommand MotionDxMinusCommand { get; private set; } = null!;
    public RelayCommand MotionDxPlusCommand { get; private set; } = null!;
    public RelayCommand MotionDyMinusCommand { get; private set; } = null!;
    public RelayCommand MotionDyPlusCommand { get; private set; } = null!;
    public RelayCommand MotionFramesMinusCommand { get; private set; } = null!;
    public RelayCommand MotionFramesPlusCommand { get; private set; } = null!;

    public string ToolHint => _tool == CreatorTool.Text ? Loc.I["creator.text.hint"] : string.Empty;

    public bool TabBrushes
    {
        get => _tab == 0;
        set { if (value) SetTab(0); }
    }

    public bool TabMotion
    {
        get => _tab == 1;
        set { if (value) SetTab(1); }
    }

    public bool TabFrames
    {
        get => _tab == 2;
        set { if (value) SetTab(2); }
    }

    private void SetTab(int tab)
    {
        if (_tab == tab) return;
        _tab = tab;
        Raise(nameof(TabBrushes));
        Raise(nameof(TabMotion));
        Raise(nameof(TabFrames));
    }

    // ---------- кадри й час ----------

    public string FrameCount => $"{_document.Count} / {CreatorDocument.MaxFrames}";

    public bool IsPlaying
    {
        get => _isPlaying;
        private set
        {
            if (_isPlaying == value) return;
            _isPlaying = value;
            Raise(nameof(IsPlaying));
            Raise(nameof(PlayLabel));
            RefreshCanvas();
        }
    }

    public string PlayLabel => _isPlaying ? Loc.I["creator.stop"] : Loc.I["creator.play"];

    public int Fps
    {
        get => _fps;
        set
        {
            int clamped = Math.Clamp(value, 5, 60);
            if (_fps == clamped) return;
            _fps = clamped;
            _document.FrameMs = (int)Math.Round(1000.0 / clamped);
            _playTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / clamped);
            Raise(nameof(Fps));
            Raise(nameof(SpeedLabel));
        }
    }

    public string SpeedLabel => $"{_fps} {Loc.I["creator.fps"]}";

    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            Raise(nameof(Name));
        }
    }

    public string StatusText => _status;

    public bool HasStatus => _status.Length > 0;

    public bool StatusFailed
    {
        get => _statusFailed;
        private set
        {
            if (_statusFailed == value) return;
            _statusFailed = value;
            Raise(nameof(StatusFailed));
        }
    }

    // ---------- малювання ----------

    public void BeginStroke(int x, int y, MouseButton button)
    {
        Stop();

        // права кнопка — не малювання: виділяємо область і копіюємо її в наступний кадр
        if (button == MouseButton.Right && _tool != CreatorTool.Text)
        {
            BeginSelection(x, y);
            return;
        }

        CommitFloating();
        bool erase = _tool == CreatorTool.Eraser;

        if (_tool == CreatorTool.Text)
        {
            EndText();
            _textX = x;
            _textY = y;
            _textLine = string.Empty;
            _textBase = (byte[])_document.Active.Clone();
            SetStatus(Loc.I["creator.text.typing"], false);
            return;
        }

        PushUndo();
        _strokeActive = true;
        _strokeErase = erase;
        _strokeBase = (byte[])_document.Active.Clone();
        _lastX = _startX = x;
        _lastY = _startY = y;

        switch (_tool)
        {
            case CreatorTool.Fill:
                PixelOps.FloodFill(_document.Active, x, y, erase);
                break;
            default:
                PixelOps.Stamp(_document.Active, x, y, _brushSize, erase, Pattern);
                break;
        }

        CommitFrame();
    }

    public void ContinueStroke(int x, int y)
    {
        if (_selecting)
        {
            _selEndX = x;
            _selEndY = y;
            UpdateSelectionRect();
            return;
        }

        if (!_strokeActive) return;
        if (x == _lastX && y == _lastY) return;

        switch (_tool)
        {
            case CreatorTool.Pencil:
            case CreatorTool.Eraser:
                PixelOps.Line(_document.Active, _lastX, _lastY, x, y, _brushSize, _strokeErase, Pattern);
                break;

            case CreatorTool.Line:
                RestoreStrokeBase();
                PixelOps.Line(_document.Active, _startX, _startY, x, y, _brushSize, _strokeErase, Pattern);
                break;

            case CreatorTool.Rect:
                RestoreStrokeBase();
                PixelOps.Rectangle(_document.Active, _startX, _startY, x, y, _brushSize, _strokeErase, Pattern);
                break;

            case CreatorTool.Oval:
                RestoreStrokeBase();
                PixelOps.Ellipse(_document.Active, _startX, _startY, x, y, _brushSize, _strokeErase, Pattern);
                break;
        }

        _lastX = x;
        _lastY = y;
        CommitFrame();
    }

    public void EndStroke()
    {
        if (_selecting)
        {
            _selecting = false;
            CommitSelection();
            return;
        }

        if (!_strokeActive) return;
        _strokeActive = false;
        _strokeBase = null;
        RefreshThumb(_document.ActiveIndex);
        Raise(nameof(FrameCount));
    }

    // ---------- перенесення області ----------

    public Rect SelectionRect => _selectionRect;

    /// <summary>Виділення «в руці»: стрілки рухають його, Enter — закріпити.</summary>
    public bool HasFloatingSelection => _floating;

    /// <summary>Документ — для тестів і дрібних перевірок.</summary>
    internal CreatorDocument Document => _document;

    private void BeginSelection(int x, int y)
    {
        EndText();
        CommitFloating();
        _selecting = true;
        _selStartX = _selEndX = x;
        _selStartY = _selEndY = y;
        UpdateSelectionRect();
    }

    private void UpdateSelectionRect()
    {
        int x = Math.Min(_selStartX, _selEndX);
        int y = Math.Min(_selStartY, _selEndY);
        int w = Math.Abs(_selEndX - _selStartX) + 1;
        int h = Math.Abs(_selEndY - _selStartY) + 1;

        _selectionRect = new Rect(x, y, w, h);
        Raise(nameof(SelectionRect));
    }

    /// <summary>
    /// Копіює виділене в наступний кадр (поточний лишається як був — це копія, не перенесення).
    /// Наступний кадр стає активним, а виділення лишається «в руці»: стрілки рухають його.
    /// </summary>
    private void CommitSelection()
    {
        Rect selection = _selectionRect;
        _selectionRect = Rect.Empty;
        Raise(nameof(SelectionRect));

        if (selection.IsEmpty || selection.Width * selection.Height < 4) return;

        int x = (int)selection.X, y = (int)selection.Y;
        int w = (int)selection.Width, h = (int)selection.Height;

        byte[] bits = PixelOps.ExtractRegion(_document.Active, x, y, w, h);
        if (PixelOps.CountPixels(bits) == 0)
        {
            SetStatus(Loc.I["creator.selection.empty"], true);
            return;
        }

        PushUndo();

        if (_document.ActiveIndex + 1 < _document.Count)
        {
            _document.Select(_document.ActiveIndex + 1);
        }
        else if (_document.CanAdd)
        {
            _document.Add();
        }
        else
        {
            SetStatus(Loc.I["creator.frames.limit"], true);
            return;
        }

        _spriteBits = bits;
        _spriteW = w;
        _spriteH = h;
        _spriteX = x;
        _spriteY = y;
        _floatBase = (byte[])_document.Active.Clone();
        _floating = true;

        PixelOps.OrBitmap(_document.Active, bits, x, y);

        RebuildThumbs();
        RefreshCanvas();
        RaiseFloating();
        _selectionRect = new Rect(x, y, w, h);
        Raise(nameof(SelectionRect));
        SetStatus($"{Loc.I["creator.selection.copied"]} · {w}×{h}", false);
    }

    /// <summary>Зсуває виділене на dx,dy пікселів (стрілки; Shift — по 4).</summary>
    public bool NudgeSelection(int dx, int dy)
    {
        if (!_floating || _spriteBits is null || _floatBase is null) return false;

        int nx = Math.Clamp(_spriteX + dx, 0, MonoCanvas.Width - _spriteW);
        int ny = Math.Clamp(_spriteY + dy, 0, MonoCanvas.Height - _spriteH);
        if (nx != _spriteX || ny != _spriteY)
        {
            _spriteX = nx;
            _spriteY = ny;
            RenderFloating();
        }

        return true;
    }

    private void RenderFloating()
    {
        if (_spriteBits is null || _floatBase is null) return;

        Array.Copy(_floatBase, _document.Active, MonoCanvas.ByteSize);
        PixelOps.OrBitmap(_document.Active, _spriteBits, _spriteX, _spriteY);

        _selectionRect = new Rect(_spriteX, _spriteY, _spriteW, _spriteH);
        Raise(nameof(SelectionRect));
        CommitFrame();
    }

    /// <summary>Закріплює виділене в кадрі (Enter або зміна інструмента/кадру).</summary>
    public void CommitFloating()
    {
        if (!_floating) return;

        _floating = false;
        _floatBase = null;
        _selectionRect = Rect.Empty;
        Raise(nameof(SelectionRect));
        Raise(nameof(HasFloatingSelection));
        RefreshThumb(_document.ActiveIndex);
    }

    /// <summary>«Далі»: закріпити поточний кадр і скопіювати виділене в наступний на тому ж місці.</summary>
    public void CopyFloatingToNext()
    {
        if (_spriteBits is null || _spriteW == 0)
        {
            SetStatus(Loc.I["creator.selection.empty"], true);
            return;
        }

        CommitFloating();
        PushUndo();

        if (_document.ActiveIndex + 1 < _document.Count)
        {
            _document.Select(_document.ActiveIndex + 1);
        }
        else if (_document.CanAdd)
        {
            _document.Add();
        }
        else
        {
            SetStatus(Loc.I["creator.frames.limit"], true);
            return;
        }

        _floatBase = (byte[])_document.Active.Clone();
        _floating = true;
        PixelOps.OrBitmap(_document.Active, _spriteBits, _spriteX, _spriteY);

        RebuildThumbs();
        RefreshCanvas();
        RaiseFloating();
        _selectionRect = new Rect(_spriteX, _spriteY, _spriteW, _spriteH);
        Raise(nameof(SelectionRect));
    }

    private void RaiseFloating()
    {
        Raise(nameof(HasFloatingSelection));
        Raise(nameof(SelectionRect));
    }

    // ---------- генератор руху ----------

    public int MotionDx
    {
        get => _motionDx;
        set
        {
            int clamped = Math.Clamp(value, -8, 8);
            if (_motionDx == clamped) return;
            _motionDx = clamped;
            Raise(nameof(MotionDx));
        }
    }

    public int MotionDy
    {
        get => _motionDy;
        set
        {
            int clamped = Math.Clamp(value, -8, 8);
            if (_motionDy == clamped) return;
            _motionDy = clamped;
            Raise(nameof(MotionDy));
        }
    }

    public int MotionFrames
    {
        get => _motionFrames;
        set
        {
            int clamped = Math.Clamp(value, 2, 60);
            if (_motionFrames == clamped) return;
            _motionFrames = clamped;
            Raise(nameof(MotionFrames));
        }
    }

    public bool MotionBounce
    {
        get => _motionBounce;
        set
        {
            if (_motionBounce == value) return;
            _motionBounce = value;
            Raise(nameof(MotionBounce));
            Raise(nameof(MotionLinear));
        }
    }

    public bool MotionLinear
    {
        get => !_motionBounce;
        set { if (value) MotionBounce = false; }
    }

    public bool MotionTrail
    {
        get => _motionTrail;
        set
        {
            if (_motionTrail == value) return;
            _motionTrail = value;
            Raise(nameof(MotionTrail));
        }
    }

    /// <summary>Малює рух по кадрах із останнього виділення.</summary>
    public void GenerateMotion()
    {
        if (_spriteBits is null || _spriteW == 0)
        {
            SetStatus(Loc.I["creator.motion.needSelection"], true);
            return;
        }

        CommitFloating();
        PushUndo();

        int added = MotionGenerator.Generate(
            _document, _spriteBits, _spriteW, _spriteH, _spriteX, _spriteY,
            _motionBounce ? MotionMode.Bounce : MotionMode.Linear,
            _motionDx, _motionDy, _motionFrames, _motionTrail);

        RebuildThumbs();
        RefreshCanvas();
        BumpSwitch(1);

        SetStatus(added > 0
            ? $"{Loc.I["creator.motion.done"]} · +{added} {Loc.I["meta.frames"]}"
            : Loc.I["creator.motion.none"], added == 0);
    }

    // ---------- кадри з клавіатури ----------

    /// <summary>Наступний кадр; на останньому — створює новий (стрілка вправо).</summary>
    public void NextFrame()
    {
        CommitFloating();

        if (_document.ActiveIndex + 1 < _document.Count)
        {
            SelectFrame(_document.ActiveIndex + 1);
            return;
        }

        if (!_document.CanAdd)
        {
            SetStatus(Loc.I["creator.frames.limit"], true);
            return;
        }

        AddFrame();
    }

    /// <summary>Попередній кадр (стрілка вліво).</summary>
    public void PreviousFrame()
    {
        CommitFloating();
        SelectFrame(Math.Max(0, _document.ActiveIndex - 1));
    }

    // ---------- перехід між кадрами ----------

    /// <summary>Лічильник переходів: полотно робить коротку анімацію, коли він змінюється.</summary>
    public int SwitchToken => _switchToken;

    /// <summary>Напрямок переходу: +1 уперед, −1 назад — щоб кадр «в'їжджав» із потрібного боку.</summary>
    public double SwitchShift => _switchShift;

    private void BumpSwitch(int direction)
    {
        _switchToken++;
        _switchShift = direction;
        Raise(nameof(SwitchToken));
        Raise(nameof(SwitchShift));
    }

    /// <summary>Символ з клавіатури для текстового інструмента.</summary>
    public void TypeCharacter(char character)
    {
        if (_tool != CreatorTool.Text) return;

        if (_textBase is null)
        {
            PushUndo();
            _textBase = (byte[])_document.Active.Clone();
        }

        _textLine += character;
        RedrawText();
    }

    public void Backspace()
    {
        if (_tool != CreatorTool.Text || _textBase is null || _textLine.Length == 0) return;
        _textLine = _textLine[..^1];
        RedrawText();
    }

    public void NewTextLine()
    {
        if (_tool != CreatorTool.Text || _textBase is null) return;
        _textBase = (byte[])_document.Active.Clone();
        _textLine = string.Empty;
        _textY += TextFont.LineHeight;
    }

    public void EndText()
    {
        if (_textBase is null) return;
        _textBase = null;
        _textLine = string.Empty;
        RefreshThumb(_document.ActiveIndex);
    }

    private void RedrawText()
    {
        if (_textBase is null) return;

        Array.Copy(_textBase, _document.Active, _document.Active.Length);
        TextFont.Draw(MonoCanvas.Wrap(_document.Active), _textLine, _textX, _textY);
        CommitFrame();
    }

    private BrushPattern Pattern => _dither ? BrushPattern.Dither50 : BrushPattern.Solid;

    private void RestoreStrokeBase()
    {
        if (_strokeBase is null) return;
        Array.Copy(_strokeBase, _document.Active, _document.Active.Length);
    }

    // ---------- кадри ----------

    public void SelectFrame(int index)
    {
        if ((uint)index >= _document.Count) return;
        EndText();
        CommitFloating();
        Stop();

        int previous = _document.ActiveIndex;
        _document.Select(index);

        foreach (FrameThumbViewModel thumb in Frames)
        {
            thumb.IsActive = Frames.IndexOf(thumb) == _document.ActiveIndex;
        }

        if (index != previous) BumpSwitch(index > previous ? 1 : -1);
        Raise(nameof(FrameCount));
        RefreshCanvas();
    }

    public void AddFrame()
    {
        if (!_document.CanAdd) return;
        PushUndo();
        EndText();
        _document.Add();
        RebuildThumbs();
        RefreshCanvas();
        BumpSwitch(1);
        SetStatus(string.Empty, false);
    }

    public void CopyFrame()
    {
        if (!_document.CanAdd) return;
        PushUndo();
        EndText();
        _document.Copy();
        RebuildThumbs();
        RefreshCanvas();
    }

    public void DeleteFrame()
    {
        if (!_document.CanDelete) return;
        PushUndo();
        EndText();
        _document.Delete();
        RebuildThumbs();
        RefreshCanvas();
    }

    public void ClearFrame()
    {
        PushUndo();
        EndText();
        _document.ClearActive();
        CommitFrame();
    }

    /// <summary>Переставити активний кадр уліво/вправо (стрілки біля кнопок кадрів).</summary>
    private void MoveActive(int delta)
    {
        int target = _document.ActiveIndex + delta;
        if (target < 0 || target >= _document.Count) return;

        PushUndo();
        EndText();
        _document.Move(_document.ActiveIndex, target);
        RebuildThumbs();
        RefreshCanvas();
    }

    // ---------- undo ----------

    public void Undo()
    {
        if (_undo.Count == 0) return;
        EndText();
        _redo.Add(_document.Capture());
        _document.Restore(_undo[^1]);
        _undo.RemoveAt(_undo.Count - 1);
        RebuildThumbs();
        RefreshCanvas();
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        EndText();
        _undo.Add(_document.Capture());
        _document.Restore(_redo[^1]);
        _redo.RemoveAt(_redo.Count - 1);
        RebuildThumbs();
        RefreshCanvas();
    }

    private void PushUndo()
    {
        _undo.Add(_document.Capture());
        if (_undo.Count > UndoDepth) _undo.RemoveAt(0);
        _redo.Clear();
    }

    // ---------- відтворення ----------

    private void TogglePlay()
    {
        if (_isPlaying) Stop();
        else
        {
            EndText();
            _playIndex = 0;
            IsPlaying = true;
            _playTimer.Start();
        }
    }

    public void Stop()
    {
        if (!_isPlaying) return;
        _playTimer.Stop();
        _playIndex = 0;
        IsPlaying = false;
    }

    /// <summary>Секція пішла з екрана — не крутимо таймер даремно.</summary>
    public void Leave()
    {
        Stop();
        EndText();
        CommitFloating();
        _selecting = false;
        _selectionRect = Rect.Empty;
        Raise(nameof(SelectionRect));
    }

    private void AdvancePlayback()
    {
        if (_document.Count == 0) return;
        _playIndex = (_playIndex + 1) % _document.Count;
        RefreshCanvas();
    }

    // ---------- збереження й відправлення ----------

    public async Task SaveAsync()
    {
        try
        {
            string title = ResolveTitle();
            byte[] blob = _document.ToBlob();
            CatalogEntry entry = _catalog.Save(title, blob, _document.Count, _document.FrameMs);

            var item = new CatalogItem(entry, _document.Frames.Select(f => (byte[])f.Clone()).ToList());
            Saved?.Invoke(item);

            SetStatus($"{Loc.I["creator.saved"]} · {title}", false);
        }
        catch (Exception exception)
        {
            SetStatus($"{Loc.I["creator.save.failed"]}: {exception.Message}", true);
        }

        await Task.CompletedTask;
    }

    public async Task SendAsync()
    {
        DeviceRecord? device = new DeviceStore().Load();
        if (device is null)
        {
            SetStatus(Loc.I["creator.send.noDevice"], true);
            return;
        }

        SetStatus(Loc.I["catalog.send.uploading"], false);

        try
        {
            string? host = await DeviceAddress.ResolveAsync(device);
            if (host is null)
            {
                SetStatus(Loc.I["catalog.send.offline"], true);
                return;
            }

            using var http = new DeviceHttp(TimeSpan.FromSeconds(90));
            int frames = await http.UploadAnimationAsync(host, device.Key, _document.ToBlob());
            SetStatus($"{Loc.I["catalog.send.done"]} · {frames} {Loc.I["meta.frames"]}", false);
        }
        catch (Exception exception)
        {
            SetStatus($"{Loc.I["catalog.send.failed"]}: {exception.Message}", true);
        }
    }

    private string ResolveTitle()
    {
        string title = Name.Trim();
        if (title.Length > 0) return title;
        return $"{Loc.I["creator.defaultName"]} {DateTime.Now:HH:mm}";
    }

    // ---------- демо для знімків ----------

    /// <summary>Малюнок для `--shot --section creator`: без нього знімок показує порожнє полотно.</summary>
    public void LoadDemo()
    {
        if (_name.Length == 0) Name = Loc.I["creator.demoName"];

        for (int f = 1; f < 4; f++)
        {
            _document.Add();
        }

        for (int f = 0; f < _document.Count; f++)
        {
            byte[] frame = _document.Frames[f];
            TextFont.Draw(MonoCanvas.Wrap(frame), "AQUADECK", 6, 4);

            int y = 30 + f * 4;
            PixelOps.Line(frame, 10, y, 60, y, 1, false);
            PixelOps.Ellipse(frame, 70, y - 8, 96, y + 8, 1, false);
            PixelOps.Stamp(frame, 100 + f * 4, y, 2, false);
        }

        _document.Select(1);
        RebuildThumbs();
        RefreshCanvas();

        // для знімків показуємо, як виглядає виділення зі штриховкою та копією в наступний кадр
        BeginStroke(66, 22, MouseButton.Right);
        ContinueStroke(102, 46);
        EndStroke();
        SetTab(1);
    }

    // ---------- службове ----------

    private void CommitFrame()
    {
        _revision++;
        Raise(nameof(Revision));
        Raise(nameof(CanvasFrame));
        RefreshThumb(_document.ActiveIndex);
    }

    private void RefreshCanvas()
    {
        _revision++;
        Raise(nameof(Revision));
        Raise(nameof(CanvasFrame));
        Raise(nameof(OnionFrame));
    }

    private void RebuildThumbs()
    {
        Frames.Clear();
        var actions = new FrameActions(
            SelectFrameThumb,
            thumb => MoveFrameThumb(thumb, -1),
            thumb => MoveFrameThumb(thumb, 1),
            CopyFrameThumb,
            ClearFrameThumb,
            DeleteFrameThumb);

        for (int i = 0; i < _document.Count; i++)
        {
            Frames.Add(new FrameThumbViewModel(_document.Frames[i], i + 1, actions)
            {
                IsActive = i == _document.ActiveIndex,
            });
        }

        Raise(nameof(FrameCount));
        Raise(nameof(CanvasFrame));
        Raise(nameof(OnionFrame));
    }

    // ---------- контекстне меню кадру ----------

    private void SelectFrameThumb(FrameThumbViewModel thumb)
    {
        int index = Frames.IndexOf(thumb);
        if (index >= 0) SelectFrame(index);
    }

    private void MoveFrameThumb(FrameThumbViewModel thumb, int delta)
    {
        int index = Frames.IndexOf(thumb);
        if (index < 0) return;

        SelectFrame(index);
        MoveActive(delta);
    }

    private void CopyFrameThumb(FrameThumbViewModel thumb)
    {
        int index = Frames.IndexOf(thumb);
        if (index < 0) return;
        SelectFrame(index);
        CopyFrame();
    }

    private void ClearFrameThumb(FrameThumbViewModel thumb)
    {
        int index = Frames.IndexOf(thumb);
        if (index < 0) return;
        SelectFrame(index);
        ClearFrame();
    }

    private void DeleteFrameThumb(FrameThumbViewModel thumb)
    {
        int index = Frames.IndexOf(thumb);
        if (index < 0) return;
        SelectFrame(index);
        DeleteFrame();
    }

    private void RefreshThumb(int index)
    {
        if ((uint)index >= Frames.Count || index != _document.ActiveIndex) return;
        Frames[index].Update(_document.Active);
    }

    private void SetStatus(string text, bool failed)
    {
        _status = text;
        StatusFailed = failed;
        Raise(nameof(StatusText));
        Raise(nameof(HasStatus));
    }

    private void RefreshTexts()
    {
        Raise(nameof(PlayLabel));
        Raise(nameof(SpeedLabel));
        Raise(nameof(ToolHint));
        Raise(nameof(FrameCount));
    }

    private void Raise(string property) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(property));
}
