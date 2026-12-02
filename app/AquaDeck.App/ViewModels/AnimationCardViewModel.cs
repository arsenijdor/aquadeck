using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Localization;
using AquaDeck.App.Rendering;
using AquaDeck.Core.Drawing;
using AquaDeck.Core.Models;
using AquaDeck.Core.Scenes;

namespace AquaDeck.App.ViewModels;

/// <summary>
/// Картка анімації. Кадрову анімацію крутимо з тими самими тривалостями, що на платі,
/// а сцену рахуємо тим самим кодом фізики, що в прошивці, — тому прев'ю не зациклюється.
/// </summary>
public sealed class AnimationCardViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly AnimationInfo _animation;
    private readonly WriteableBitmap _bitmap;
    private readonly byte[] _scratch = new byte[FrameBitmap.PixelBytes];
    private readonly double _totalMs;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly SceneSimulator? _scene;
    private readonly MonoCanvas _sceneCanvas = new();
    private int _frame;
    private int _frameChanges;
    private float _sceneClock;

    private readonly Action<AnimationCardViewModel>? _onSelected;
    private bool _isSelected;
    private string _sendStatus = string.Empty;
    private bool _sendFailed;

    public AnimationCardViewModel(AnimationInfo animation, Action<AnimationCardViewModel>? onSelected = null)
    {
        _animation = animation;
        _onSelected = onSelected;
        SelectCommand = new RelayCommand(() => _onSelected?.Invoke(this));
        _totalMs = Math.Max(1, animation.DurationsMs.Sum());
        _bitmap = FrameBitmap.Create();
        FrameBitmap.Write(_bitmap, animation.Frames[0], _scratch);

        // сцені кадри не потрібні: рух рахує симулятор
        _scene = animation.IsScene ? SceneSimulator.Create(animation.SceneId) : null;
        if (_scene is not null)
        {
            _sceneCanvas.Clear();
            _scene.Draw(_sceneCanvas, 0f, 0f);
            FrameBitmap.Write(_bitmap, _sceneCanvas.Buffer, _scratch);
        }

        Loc.I.PropertyChanged += OnLocalizationChanged;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public RelayCommand SelectCommand { get; }

    public string TitleKey => _animation.TitleKey;

    public AnimationInfo Animation => _animation;

    public string Title => _animation.Title ?? Loc.I[_animation.TitleKey];

    /// <summary>Картка розкрита (більша й з кнопкою відправлення).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public string SendStatus
    {
        get => _sendStatus;
        private set
        {
            _sendStatus = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SendStatus)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(HasSendStatus)));
        }
    }

    public bool HasSendStatus => _sendStatus.Length > 0;

    public bool SendFailed
    {
        get => _sendFailed;
        private set
        {
            _sendFailed = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SendFailed)));
        }
    }

    public void SetSendStatus(string text, bool failed)
    {
        SendStatus = text;
        SendFailed = failed;
    }

    public string Meta => _animation.IsScene
        ? $"{_animation.Width}×{_animation.Height} · {Loc.I["meta.scene"]}"
        : $"{_animation.Width}×{_animation.Height} · {_animation.Frames.Count} {Loc.I["meta.frames"]} · " +
          $"{_animation.DurationSeconds:0.0} {Loc.I["meta.seconds"]}";

    public ImageSource Preview => _bitmap;

    /// <summary>Скільки разів прев'ю змінило кадр (монотонно) — для вимірювання частоти.</summary>
    public int FrameCount => _frameChanges;

    /// <summary>Рухає прев'ю. Викликається спільним таймером каталогу — один на все вікно.</summary>
    public void Advance()
    {
        if (_scene is not null)
        {
            AdvanceScene();
            return;
        }

        double position = _clock.Elapsed.TotalMilliseconds % _totalMs;
        int index = 0;
        double boundary = _animation.DurationsMs[0];
        while (position >= boundary && index < _animation.Frames.Count - 1)
        {
            index++;
            boundary += _animation.DurationsMs[index];
        }

        if (index == _frame) return;
        _frame = index;
        _frameChanges++;
        FrameBitmap.Write(_bitmap, _animation.Frames[_frame], _scratch);
    }

    /// <summary>Крок сцени — за реальним часом між кадрами, як на платі.</summary>
    private void AdvanceScene()
    {
        float now = (float)_clock.Elapsed.TotalSeconds;
        float dt = now - _sceneClock;
        _sceneClock = now;
        if (dt > 0.1f) dt = 0.1f;      // вікно було згорнуто — не телепортуємо рибку
        if (dt < 0f) dt = 0f;

        _sceneCanvas.Clear();
        _scene!.Draw(_sceneCanvas, now, dt);
        FrameBitmap.Write(_bitmap, _sceneCanvas.Buffer, _scratch);
        _frameChanges++;
    }

    private void OnLocalizationChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is "Item[]")
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Title)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Meta)));
        }
    }

    public void Dispose()
    {
        Loc.I.PropertyChanged -= OnLocalizationChanged;
    }
}
