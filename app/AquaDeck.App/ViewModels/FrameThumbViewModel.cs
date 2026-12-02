using System.ComponentModel;
using System.Windows.Media.Imaging;
using AquaDeck.App.Infrastructure;
using AquaDeck.App.Rendering;

namespace AquaDeck.App.ViewModels;

/// <summary>
/// Що можна зробити з кадром із контекстного меню в таймлайні.
/// Передається набором дій, щоб мініатюра не тягнула весь CreatorViewModel.
/// </summary>
public sealed record FrameActions(
    Action<FrameThumbViewModel> Select,
    Action<FrameThumbViewModel> MoveLeft,
    Action<FrameThumbViewModel> MoveRight,
    Action<FrameThumbViewModel> Duplicate,
    Action<FrameThumbViewModel> Clear,
    Action<FrameThumbViewModel> Delete);

/// <summary>Мініатюра кадру в таймлайні. Своя картинка, щоб не перемальовувати весь список.</summary>
public sealed class FrameThumbViewModel : INotifyPropertyChanged
{
    private readonly byte[] _scratch = new byte[FrameBitmap.PixelBytes];
    private int _number;
    private bool _isActive;

    public FrameThumbViewModel(byte[] frame, int number, FrameActions? actions = null)
    {
        Bitmap = FrameBitmap.Create();
        FrameBitmap.Write(Bitmap, frame, _scratch);
        _number = number;

        SelectCommand = new RelayCommand(() => actions?.Select(this));
        MoveLeftCommand = new RelayCommand(() => actions?.MoveLeft(this));
        MoveRightCommand = new RelayCommand(() => actions?.MoveRight(this));
        DuplicateCommand = new RelayCommand(() => actions?.Duplicate(this));
        ClearCommand = new RelayCommand(() => actions?.Clear(this));
        DeleteCommand = new RelayCommand(() => actions?.Delete(this));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public WriteableBitmap Bitmap { get; }

    public RelayCommand SelectCommand { get; }
    public RelayCommand MoveLeftCommand { get; }
    public RelayCommand MoveRightCommand { get; }
    public RelayCommand DuplicateCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand DeleteCommand { get; }

    public int Number
    {
        get => _number;
        set
        {
            if (_number == value) return;
            _number = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Number)));
        }
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value) return;
            _isActive = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsActive)));
        }
    }

    public void Update(byte[] frame) => FrameBitmap.Write(Bitmap, frame, _scratch);
}
