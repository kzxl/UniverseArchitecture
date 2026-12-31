using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;

namespace App.Shell;

public partial class MainWindow : Window
{
    private readonly ShellViewModel _shell;
    private bool _closeApproved;

    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = _shell = shell;
    }

    /// <summary>Closing là sự kiện đồng bộ, còn việc hỏi màn hình là async: hủy trước, đóng lại khi được phép.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closeApproved || e.Cancel)
            return;

        e.Cancel = true;

        // Ra khỏi sự kiện Closing trước, vì không được gọi Close() khi cửa sổ đang đóng.
        await Dispatcher.Yield();

        if (!await _shell.Navigation.TryCloseCurrentAsync())
            return;

        _closeApproved = true;
        Close();
    }
}
