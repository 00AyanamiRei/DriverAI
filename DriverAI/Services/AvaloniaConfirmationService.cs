using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using DriverAI.Core.Interfaces;
using DriverAI.Core.Models;
using DriverAI.Resources;

namespace DriverAI.Services;

public sealed class AvaloniaConfirmationService : IConfirmationService
{
    public Task<bool> ConfirmRemovalDryRunAsync(RemovalDryRunResult dryRun)
    {
        var affected = dryRun.AffectedDevicesOrPrinters.Count > 0
            ? string.Join("\n• ", dryRun.AffectedDevicesOrPrinters)
            : dryRun.Driver.DeviceName;

        var message = string.Format(
            Strings.ConfirmRemovalMessage,
            dryRun.Driver.DeviceName,
            dryRun.Driver.InfName,
            affected);

        return ShowConfirmDialogAsync(
            Strings.ConfirmRemovalTitle,
            message,
            Strings.ConfirmRemovalButton,
            Strings.ButtonCancel);
    }

    public Task<bool> ConfirmContinueWithoutRestorePointAsync(RestorePointStatus status)
    {
        var reason = status == RestorePointStatus.FrequencyLimitReached
            ? Strings.RestorePointLimitMessage
            : Strings.RestorePointDisabledMessage;

        var message = string.Format(Strings.ConfirmContinueWithoutRestorePoint, reason);

        return ShowConfirmDialogAsync(
            Strings.ConfirmRestorePointTitle,
            message,
            Strings.ButtonContinue,
            Strings.ButtonCancel);
    }

    private static Task<bool> ShowConfirmDialogAsync(
        string title,
        string message,
        string confirmText,
        string cancelText)
    {
        return Dispatcher.UIThread.InvokeAsync(async () =>
        {
            var owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (owner is null)
                return false;

            var dialog = new Window
            {
                Title = title,
                MinWidth = 380,
                MaxWidth = 520,
                SizeToContent = SizeToContent.WidthAndHeight,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                CanResize = false
            };

            var yesButton = new Button { Content = confirmText, MinWidth = 90 };
            var noButton = new Button { Content = cancelText, MinWidth = 90 };

            yesButton.Click += (_, _) => dialog.Close(true);
            noButton.Click += (_, _) => dialog.Close(false);

            dialog.Content = new StackPanel
            {
                Margin = new Thickness(16),
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { noButton, yesButton }
                    }
                }
            };

            return await dialog.ShowDialog<bool>(owner);
        });
    }
}