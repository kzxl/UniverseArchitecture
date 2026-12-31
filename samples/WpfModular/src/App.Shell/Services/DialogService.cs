using System.Windows;
using App.Contracts;

namespace App.Shell.Services;

public sealed class DialogService : IDialogService
{
    /// <summary>Mặc định là No, để bấm Enter nhầm không làm mất dữ liệu.</summary>
    public Task<bool> ConfirmAsync(string title, string message) =>
        Task.FromResult(Show(title, message, MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);

    public Task ShowErrorAsync(string title, string message)
    {
        Show(title, message, MessageBoxButton.OK, MessageBoxImage.Error, MessageBoxResult.OK);
        return Task.CompletedTask;
    }

    private static MessageBoxResult Show(
        string title, string message, MessageBoxButton buttons, MessageBoxImage image, MessageBoxResult defaultResult) =>
        Application.Current.MainWindow is { IsVisible: true } owner
            ? MessageBox.Show(owner, message, title, buttons, image, defaultResult)
            : MessageBox.Show(message, title, buttons, image, defaultResult);
}
