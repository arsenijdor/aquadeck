using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using AquaDeck.App.ViewModels;

namespace AquaDeck.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel();
        SourceInitialized += (_, _) => ApplyDarkChrome();
    }

    /// <summary>
    /// Заголовок вікна в темному режимі. Без цього над чорним інтерфейсом висить біла
    /// смуга Windows і весь «приладовий» вигляд розсипається.
    /// </summary>
    private void ApplyDarkChrome()
    {
        try
        {
            nint handle = new WindowInteropHelper(this).Handle;
            int dark = 1;

            // 20 — DWMWA_USE_IMMERSIVE_DARK_MODE (Win10 2004+), 19 — той самий атрибут у старіших збірках
            if (DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, 19, ref dark, sizeof(int));
            }
        }
        catch (DllNotFoundException)
        {
            // дуже стара Windows — лишаємо системний заголовок
        }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);
}
