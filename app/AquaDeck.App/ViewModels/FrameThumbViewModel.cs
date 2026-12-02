using System.ComponentModel;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AquaDeck.App.Rendering;

namespace AquaDeck.App.ViewModels;

/// <summary>Мініатюра кадру в таймлайні. Своя картинка, щоб не перемальовувати весь список.</summary>
public sealed class FrameThumbViewModel : INotifyPropertyChanged
{
    private readonly byte[] _scratch = new byte[FrameBitmap.PixelBytes];
    private int _number;
    private bool _isActive;

    public FrameThumbViewModel(byte[] frame, int number)
    {
        Bitmap = FrameBitmap.Create();
        FrameBitmap.Write(Bitmap, frame, _scratch);
        _number = number;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public WriteableBitmap Bitmap { get; }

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
