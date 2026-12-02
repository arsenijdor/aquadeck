using System.Windows;
using System.Windows.Controls;
using AquaDeck.App.ViewModels;

namespace AquaDeck.App.Views;

/// <summary>
/// PasswordBox не можна прив'язати до VM напряму (у ньому немає DependencyProperty для тексту),
/// тому віддаємо значення вручну під час зміни.
/// </summary>
public partial class ConnectPanel : UserControl
{
    public ConnectPanel()
    {
        InitializeComponent();
    }

    private void WifiPassword_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is ConnectViewModel viewModel && sender is PasswordBox box)
        {
            viewModel.Password = box.Password;
        }
    }
}
