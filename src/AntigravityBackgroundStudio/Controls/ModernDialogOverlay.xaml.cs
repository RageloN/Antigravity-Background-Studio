using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace AntigravityBackgroundStudio.Controls;

public enum ModernDialogKind
{
    Confirm = 0,
    Warning = 1,
    Error = 2,
    Info = 3,
}

public partial class ModernDialogOverlay : UserControl
{
    private TaskCompletionSource<bool>? _pendingTcs;
    private bool _isClosing;
    private bool _canCancel;

    public ModernDialogOverlay()
    {
        InitializeComponent();
    }

    public Task<bool> ShowAsync(
        ModernDialogKind kind,
        string title,
        string message,
        string primaryButtonText,
        string? secondaryButtonText = null,
        string? closeTooltip = null)
    {
        _pendingTcs?.TrySetResult(false);
        _pendingTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _isClosing = false;
        _canCancel = !string.IsNullOrWhiteSpace(secondaryButtonText);

        TitleTextBlock.Text = title;
        MessageTextBlock.Text = message;
        PrimaryButton.Content = primaryButtonText;
        CloseButton.ToolTip = closeTooltip;

        if (_canCancel)
        {
            SecondaryButton.Content = secondaryButtonText;
            SecondaryButton.Visibility = Visibility.Visible;
        }
        else
        {
            SecondaryButton.Visibility = Visibility.Collapsed;
        }

        ApplyVariantVisuals(kind);

        Visibility = Visibility.Visible;
        AnimateIn();

        Dispatcher.BeginInvoke(() =>
        {
            PrimaryButton.Focus();
            Keyboard.Focus(PrimaryButton);
        });

        return _pendingTcs.Task;
    }

    private void ApplyVariantVisuals(ModernDialogKind kind)
    {
        (Color bg, Color border, Color stroke, string geometry) = kind switch
        {
            ModernDialogKind.Warning => (
                Color.FromRgb(0x2B, 0x24, 0x17),
                Color.FromRgb(0x4F, 0x40, 0x24),
                Color.FromRgb(0xF9, 0xE2, 0xAF),
                "M 12,3 L 21.5,19.5 A 1,1 0 0 1 20.6,21 L 3.4,21 A 1,1 0 0 1 2.5,19.5 Z M 12,9.5 L 12,14 M 12,17.2 L 12,17.4"
            ),
            ModernDialogKind.Error => (
                Color.FromRgb(0x2E, 0x1A, 0x23),
                Color.FromRgb(0x59, 0x2B, 0x3D),
                Color.FromRgb(0xF3, 0x8B, 0xA8),
                "M 12,2.5 A 9.5,9.5 0 1 1 11.99,2.5 Z M 9,9 L 15,15 M 15,9 L 9,15"
            ),
            ModernDialogKind.Info => (
                Color.FromRgb(0x16, 0x27, 0x34),
                Color.FromRgb(0x28, 0x48, 0x5F),
                Color.FromRgb(0x89, 0xDC, 0xEB),
                "M 12,2.5 A 9.5,9.5 0 1 1 11.99,2.5 Z M 12,11 L 12,16.5 M 12,7.8 L 12,8"
            ),
            _ => (
                Color.FromRgb(0x1A, 0x24, 0x3C),
                Color.FromRgb(0x31, 0x45, 0x72),
                Color.FromRgb(0x7A, 0xA2, 0xF7),
                "M 12,2.5 A 9.5,9.5 0 1 1 11.99,2.5 Z M 9.3,9.2 A 2.8,2.8 0 0 1 14.8,9.8 C 14.8,11.6 12,12 12,13.8 M 12,17 L 12,17.2"
            ),
        };

        IconBadge.Background = new SolidColorBrush(bg);
        IconBadge.BorderBrush = new SolidColorBrush(border);
        IconPath.Stroke = new SolidColorBrush(stroke);
        IconPath.Data = Geometry.Parse(geometry);
    }

    private void AnimateIn()
    {
        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        BackdropScrim.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(160))
        {
            EasingFunction = easeOut,
        });

        DialogCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = easeOut,
        });

        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(190))
        {
            EasingFunction = easeOut,
        });

        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(190))
        {
            EasingFunction = easeOut,
        });
    }

    private void CloseWithResult(bool accepted)
    {
        if (_isClosing)
        {
            return;
        }

        _isClosing = true;
        var tcs = _pendingTcs;
        _pendingTcs = null;

        var easeIn = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fadeBackdrop = new DoubleAnimation(BackdropScrim.Opacity, 0.0, TimeSpan.FromMilliseconds(130))
        {
            EasingFunction = easeIn,
        };
        var fadeCard = new DoubleAnimation(DialogCard.Opacity, 0.0, TimeSpan.FromMilliseconds(130))
        {
            EasingFunction = easeIn,
        };
        var scaleOutX = new DoubleAnimation(CardScale.ScaleX, 0.95, TimeSpan.FromMilliseconds(130))
        {
            EasingFunction = easeIn,
        };
        var scaleOutY = new DoubleAnimation(CardScale.ScaleY, 0.95, TimeSpan.FromMilliseconds(130))
        {
            EasingFunction = easeIn,
        };

        fadeCard.Completed += (_, _) =>
        {
            Visibility = Visibility.Collapsed;
            _isClosing = false;
            tcs?.TrySetResult(accepted);
        };

        BackdropScrim.BeginAnimation(OpacityProperty, fadeBackdrop);
        DialogCard.BeginAnimation(OpacityProperty, fadeCard);
        CardScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleOutX);
        CardScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleOutY);
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => CloseWithResult(true);

    private void OnCancelClick(object sender, RoutedEventArgs e) => CloseWithResult(false);

    private void OnBackdropClick(object sender, MouseButtonEventArgs e) => CloseWithResult(false);

    private void OnOverlayPreviewKeyDown(object sender, KeyEventArgs e)
    {
        TryHandleKeyDown(e);
    }

    public bool TryHandleKeyDown(KeyEventArgs e)
    {
        if (Visibility != Visibility.Visible)
        {
            return false;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CloseWithResult(false);
            return true;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            bool cancelFocused = _canCancel && SecondaryButton.IsKeyboardFocused;
            CloseWithResult(!cancelFocused);
            return true;
        }

        return false;
    }
}
