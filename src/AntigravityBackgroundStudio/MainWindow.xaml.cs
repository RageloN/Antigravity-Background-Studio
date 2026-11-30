using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using AntigravityBackgroundStudio.Controls;
using AntigravityBackgroundStudio.Core.Models;
using AntigravityBackgroundStudio.Core.Services;
using AntigravityBackgroundStudio.Localization;
using Microsoft.Win32;

namespace AntigravityBackgroundStudio;

public sealed class CategoryChipItem
{
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required Brush Background { get; init; }
    public required Brush Foreground { get; init; }
    public required Brush BorderBrush { get; init; }
}

public sealed class PresetGalleryItem : INotifyPropertyChanged
{
    private bool _isSelected;

    public required PresetWallpaper Preset { get; init; }
    public required string DisplayName { get; init; }
    public required ImageSource Thumbnail { get; init; }

    public required bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class SavedGalleryItem : INotifyPropertyChanged
{
    private bool _isSelected;

    public required SavedWallpaperEntry Entry { get; init; }
    public required string EntryId { get; init; }
    public required string DisplayName { get; init; }
    public required string TooltipText { get; init; }
    public required string DeleteTooltip { get; init; }
    public required ImageSource Thumbnail { get; init; }

    public required bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow : Window, INotifyPropertyChanged
{
    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const string AllCategoryKey = "__all__";

    private static readonly Brush ActiveTabBg = new SolidColorBrush(Color.FromRgb(0x1C, 0x20, 0x2E));
    private static readonly Brush InactiveTabBg = Brushes.Transparent;
    private static readonly Brush ActivePillBg = new SolidColorBrush(Color.FromRgb(0x7A, 0xA2, 0xF7));
    private static readonly Brush ActivePillFg = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12));
    private static readonly Brush InactivePillFg = new SolidColorBrush(Color.FromRgb(0x98, 0xA2, 0xB8));
    private static readonly Brush ChipInactiveBg = new SolidColorBrush(Color.FromRgb(0x18, 0x1B, 0x27));
    private static readonly Brush ChipInactiveBorder = new SolidColorBrush(Color.FromRgb(0x25, 0x2A, 0x3A));

    private readonly WallpaperLibraryService _library = new();
    private readonly AntigravityPatcher _patcher = new();
    private readonly IReadOnlyList<PresetWallpaper> _presets;

    private AppConfig _config;
    private UiStrings _strings;
    private BackgroundSettings _currentSettings;
    private string? _installDirectory;
    private bool _showingPresetsTab = true;
    private string _selectedCategoryKey = AllCategoryKey;
    private bool _isSyncingUi;

    private string? _selectedSourceType; // "preset" | "saved"
    private string? _selectedWallpaperId;
    private byte[]? _selectedImageBytes;
    private string _selectedImageExt = ".png";
    private string _selectedDisplayName = "-";
    private string? _lastPreviewKey;

    private int _galleryColumns = 2;
    private double _galleryCardHeight = 116.0;

    public event PropertyChangedEventHandler? PropertyChanged;

    public int GalleryColumns
    {
        get => _galleryColumns;
        private set
        {
            if (_galleryColumns != value)
            {
                _galleryColumns = value;
                OnPropertyChanged();
            }
        }
    }

    public double GalleryCardHeight
    {
        get => _galleryCardHeight;
        private set
        {
            if (Math.Abs(_galleryCardHeight - value) >= 0.5)
            {
                _galleryCardHeight = value;
                OnPropertyChanged();
            }
        }
    }

    static MainWindow()
    {
        ActiveTabBg.Freeze();
        ActivePillBg.Freeze();
        ActivePillFg.Freeze();
        InactivePillFg.Freeze();
        ChipInactiveBg.Freeze();
        ChipInactiveBorder.Freeze();
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public MainWindow()
    {
        _isSyncingUi = true;
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;

        _config = _library.LoadConfig();
        _strings = UiStrings.ForLanguage(_config.Language);
        _currentSettings = _config.CurrentSettings.Clone();
        _presets = WallpaperLibraryService.LoadEmbeddedPresets(typeof(App).Assembly);

        ResolveInstallDirectoryOnStartup();
        if (string.IsNullOrWhiteSpace(_installDirectory) || !AntigravityLocator.IsValidInstallDirectory(_installDirectory))
        {
            SettingsDrawer.Visibility = Visibility.Visible;
        }

        InitializeInitialSelection();
        ApplyLocalization();
        SyncControlsFromSettings();
        RefreshAllViews();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            int enabled = 1;
            _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref enabled, sizeof(int));
        }
        catch
        {
            // Older Windows builds ignore immersive dark mode safely.
        }
    }

    private void ResolveInstallDirectoryOnStartup()
    {
        if (!string.IsNullOrWhiteSpace(_config.AntigravityInstallPath) &&
            AntigravityLocator.IsValidInstallDirectory(_config.AntigravityInstallPath))
        {
            _installDirectory = _config.AntigravityInstallPath;
            return;
        }

        _installDirectory = AntigravityLocator.FindInstallDirectory();
        if (!string.IsNullOrWhiteSpace(_installDirectory))
        {
            _config.AntigravityInstallPath = _installDirectory;
            _library.SaveConfig(_config);
        }
    }

    private void InitializeInitialSelection()
    {
        if (string.Equals(_config.ActiveSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(_config.ActiveWallpaperId))
        {
            var saved = _config.SavedWallpapers.FirstOrDefault(w =>
                string.Equals(w.Id, _config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase));
            if (saved is not null && TrySelectSavedEntry(saved, applyEntrySettings: false))
            {
                _showingPresetsTab = false;
                return;
            }
        }

        if (string.Equals(_config.ActiveSourceType, "preset", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(_config.ActiveWallpaperId))
        {
            var preset = _presets.FirstOrDefault(p =>
                string.Equals(p.Id, _config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p.FileName, _config.ActiveWallpaperId, StringComparison.OrdinalIgnoreCase));
            if (preset is not null)
            {
                SelectPreset(preset);
                _showingPresetsTab = true;
                return;
            }
        }

        if (_presets.Count > 0)
        {
            var defaultPreset = _presets
                .OrderBy(p => GetCategorySortRank(p.CategoryKey))
                .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                .First();
            SelectPreset(defaultPreset);
        }
        else if (_config.SavedWallpapers.Count > 0)
        {
            TrySelectSavedEntry(_config.SavedWallpapers[0], applyEntrySettings: false);
            _showingPresetsTab = false;
        }
    }

    private void ApplyLocalization()
    {
        _isSyncingUi = true;
        try
        {
            Title = _strings.AppTitle;
            TitleText.Text = _strings.AppTitle;
            DropTitleText.Text = _strings.DropTitle;
            BrowseFileButton.Content = _strings.BrowseFileButton;
            TabPresetsText.Text = _strings.TabPresets;
            TabSavedText.Text = _strings.TabSaved;
            EmptySavedTitleText.Text = _strings.EmptySavedTitle;
            EmptySavedHintText.Text = _strings.EmptySavedHint;
            OpacityLabelText.Text = _strings.OpacityLabel;
            BlurLabelText.Text = _strings.BlurLabel;
            FitLabelText.Text = _strings.FitLabel;
            FitCoverButton.Content = _strings.FitCover;
            FitContainButton.Content = _strings.FitContain;
            FitCenterButton.Content = _strings.FitCenter;
            InstallPathLabelText.Text = _strings.InstallPathLabel;
            BrowseFolderButton.Content = _strings.BrowseFolderButton;
            SettingsToggleButton.ToolTip = _strings.SettingsTooltip;
            AutoRestoreLabelText.Text = _strings.AutoRestoreToggle;
            ApplyAndLaunchButton.Content = _strings.ApplyAndLaunchButton;
            ApplyOnlyButton.Content = _strings.ApplyOnlyButton;
            RestoreOriginalButton.Content = _strings.RestoreOriginalButton;
            MockupGreetingText.Text = _strings.MockupGreeting;
            MockupComposerText.Text = _strings.MockupComposer;

            bool isTr = _strings.LanguageCode == "tr";
            LangTrButton.Background = isTr ? ActivePillBg : InactiveTabBg;
            LangTrButton.Foreground = isTr ? ActivePillFg : InactivePillFg;
            LangEnButton.Background = !isTr ? ActivePillBg : InactiveTabBg;
            LangEnButton.Foreground = !isTr ? ActivePillFg : InactivePillFg;

            AutoRestoreCheckBox.IsChecked = _config.AutoRestoreOnStartup || StartupRegistrationService.IsEnabled();
        }
        finally
        {
            _isSyncingUi = false;
        }
    }

    private void SyncControlsFromSettings()
    {
        _isSyncingUi = true;
        try
        {
            OpacitySlider.Value = Math.Clamp(_currentSettings.OpacityPercent, 0, 95);
            BlurSlider.Value = Math.Clamp(_currentSettings.BlurPx, 0, 20);
            UpdateSliderValueTexts();
            UpdateFitButtonHighlights();
        }
        finally
        {
            _isSyncingUi = false;
        }
    }

    private void RefreshAllViews()
    {
        RefreshGalleryTabs();
        RefreshCategoryChips();
        RefreshPresetsGallery();
        RefreshSavedGallery();
        RefreshLivePreview();
        RefreshInstallStatus();
    }

    private void RefreshGalleryTabs(bool animate = false)
    {
        PresetsTabButton.Background = _showingPresetsTab ? ActiveTabBg : InactiveTabBg;
        TabPresetsText.Foreground = _showingPresetsTab ? Brushes.White : InactivePillFg;
        SavedTabButton.Background = !_showingPresetsTab ? ActiveTabBg : InactiveTabBg;
        TabSavedText.Foreground = !_showingPresetsTab ? Brushes.White : InactivePillFg;

        CategoryFilterBar.Visibility = _showingPresetsTab ? Visibility.Visible : Visibility.Collapsed;
        PresetsScrollViewer.Visibility = _showingPresetsTab ? Visibility.Visible : Visibility.Collapsed;
        SavedGalleryPanel.Visibility = !_showingPresetsTab ? Visibility.Visible : Visibility.Collapsed;
        PresetsCountText.Text = _presets.Count.ToString();
        SavedCountText.Text = _config.SavedWallpapers.Count.ToString();

        if (!animate)
        {
            return;
        }

        if (_showingPresetsTab)
        {
            AnimateFade(CategoryFilterBar, 0.25, 1.0, 160);
            AnimateFade(PresetsScrollViewer, 0.20, 1.0, 180);
            AnimateTranslateY(PresetsSlide, 8.0, 0.0, 200);
        }
        else
        {
            AnimateFade(SavedGalleryPanel, 0.20, 1.0, 180);
            AnimateTranslateY(SavedSlide, 8.0, 0.0, 200);
        }
    }

    private static int GetCategorySortRank(string categoryKey) => categoryKey.ToLowerInvariant() switch
    {
        "sade" or "minimal" => 0,
        "soyut" or "abstract" => 1,
        "manzara" or "scenery" => 2,
        "araba" or "cars" => 3,
        "oyun-film" or "oyun & film" or "games-film" or "games & film" => 4,
        "uzay" or "space" => 5,
        "anime" => 6,
        "doğa" or "doga" or "nature" => 7,
        _ => 100,
    };

    private void RefreshCategoryChips()
    {
        bool isTr = _strings.LanguageCode == "tr";
        var categories = _presets
            .Select(p => p.CategoryKey)
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(GetCategorySortRank)
            .ThenBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.Equals(_selectedCategoryKey, AllCategoryKey, StringComparison.OrdinalIgnoreCase) &&
            !categories.Contains(_selectedCategoryKey, StringComparer.OrdinalIgnoreCase))
        {
            _selectedCategoryKey = AllCategoryKey;
        }

        var chips = new List<CategoryChipItem>
        {
            CreateCategoryChip(AllCategoryKey, _strings.CategoryAll),
        };

        foreach (string catKey in categories)
        {
            chips.Add(CreateCategoryChip(catKey, WallpaperLibraryService.LocalizeCategory(catKey, isTr)));
        }

        CategoryChipsItemsControl.ItemsSource = chips;
    }

    private CategoryChipItem CreateCategoryChip(string key, string label)
    {
        bool active = string.Equals(_selectedCategoryKey, key, StringComparison.OrdinalIgnoreCase);
        return new CategoryChipItem
        {
            Key = key,
            Label = label,
            Background = active ? ActivePillBg : ChipInactiveBg,
            Foreground = active ? ActivePillFg : InactivePillFg,
            BorderBrush = active ? ActivePillBg : ChipInactiveBorder,
        };
    }

    private void RefreshPresetsGallery()
    {
        IEnumerable<PresetWallpaper> filtered = _presets
            .OrderBy(p => GetCategorySortRank(p.CategoryKey))
            .ThenBy(p => p.Id, StringComparer.OrdinalIgnoreCase);
        if (!string.Equals(_selectedCategoryKey, AllCategoryKey, StringComparison.OrdinalIgnoreCase))
        {
            filtered = filtered.Where(p =>
                string.Equals(p.CategoryKey, _selectedCategoryKey, StringComparison.OrdinalIgnoreCase));
        }

        var items = filtered.Select(p =>
        {
            bool isSelected = string.Equals(_selectedSourceType, "preset", StringComparison.OrdinalIgnoreCase) &&
                              (string.Equals(_selectedWallpaperId, p.Id, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(_selectedWallpaperId, p.FileName, StringComparison.OrdinalIgnoreCase));
            return new PresetGalleryItem
            {
                Preset = p,
                DisplayName = p.DisplayName,
                Thumbnail = LoadBitmapFromBytes(p.ImageBytes, decodePixelWidth: 420),
                IsSelected = isSelected,
            };
        }).ToList();

        PresetsItemsControl.ItemsSource = items;
    }

    private void RefreshSavedGallery()
    {
        EmptySavedState.Visibility = _config.SavedWallpapers.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SavedScrollViewer.Visibility = _config.SavedWallpapers.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        var items = new List<SavedGalleryItem>();
        foreach (var entry in _config.SavedWallpapers)
        {
            string thumbPath = _library.GetThumbnailPath(entry);
            if (!File.Exists(thumbPath))
            {
                continue;
            }

            bool isSelected = string.Equals(_selectedSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
                              string.Equals(_selectedWallpaperId, entry.Id, StringComparison.OrdinalIgnoreCase);

            string fitLabel = FormatFitLabel(entry.Settings.FitMode);
            items.Add(new SavedGalleryItem
            {
                Entry = entry,
                EntryId = entry.Id,
                DisplayName = entry.OriginalFileName,
                TooltipText = $"{entry.OriginalFileName} ({entry.Settings.OpacityPercent}% / {entry.Settings.BlurPx}px / {fitLabel})",
                DeleteTooltip = _strings.DeleteTooltip,
                Thumbnail = LoadBitmapFromFileWithoutLock(thumbPath, decodePixelWidth: 420),
                IsSelected = isSelected,
            });
        }

        SavedItemsControl.ItemsSource = items;
    }

    private void UpdateGallerySelectionStates()
    {
        if (PresetsItemsControl.ItemsSource is IEnumerable<PresetGalleryItem> presetItems)
        {
            foreach (var item in presetItems)
            {
                item.IsSelected = string.Equals(_selectedSourceType, "preset", StringComparison.OrdinalIgnoreCase) &&
                                  (string.Equals(_selectedWallpaperId, item.Preset.Id, StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(_selectedWallpaperId, item.Preset.FileName, StringComparison.OrdinalIgnoreCase));
            }
        }

        if (SavedItemsControl.ItemsSource is IEnumerable<SavedGalleryItem> savedItems)
        {
            foreach (var item in savedItems)
            {
                item.IsSelected = string.Equals(_selectedSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
                                  string.Equals(_selectedWallpaperId, item.Entry.Id, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    private void RefreshLivePreview()
    {
        SelectedWallpaperNameText.Text = _selectedDisplayName;

        string? nextKey = _selectedImageBytes is { Length: > 0 }
            ? $"{_selectedSourceType}:{_selectedWallpaperId}:{_selectedImageBytes.Length}"
            : null;

        if (!string.Equals(_lastPreviewKey, nextKey, StringComparison.Ordinal))
        {
            _lastPreviewKey = nextKey;

            if (_selectedImageBytes is { Length: > 0 })
            {
                var nextBitmap = LoadBitmapFromBytes(_selectedImageBytes, decodePixelWidth: 1280);
                if (PreviewImageFront.Source is ImageSource previousSource)
                {
                    PreviewImageBack.Source = previousSource;
                    PreviewImageFront.BeginAnimation(OpacityProperty, null);
                    PreviewImageFront.Source = nextBitmap;
                    var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(240))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    };
                    fadeIn.Completed += (_, _) =>
                    {
                        if (ReferenceEquals(PreviewImageFront.Source, nextBitmap))
                        {
                            PreviewImageBack.Source = null;
                        }
                    };
                    PreviewImageFront.BeginAnimation(OpacityProperty, fadeIn);
                }
                else
                {
                    PreviewImageBack.Source = null;
                    PreviewImageFront.BeginAnimation(OpacityProperty, null);
                    PreviewImageFront.Opacity = 1.0;
                    PreviewImageFront.Source = nextBitmap;
                }
            }
            else
            {
                PreviewImageBack.Source = null;
                PreviewImageFront.Source = null;
            }
        }

        PreviewDimOverlay.Opacity = Math.Clamp(_currentSettings.OpacityPercent, 0, 95) / 100.0;
        PreviewBlurEffect.Radius = Math.Clamp(_currentSettings.BlurPx, 0, 20);
        double blurScale = _currentSettings.BlurPx > 0 ? 1.05 : 1.0;
        PreviewBlurEdgeScale.ScaleX = blurScale;
        PreviewBlurEdgeScale.ScaleY = blurScale;

        Stretch fitStretch = _currentSettings.FitMode switch
        {
            BackgroundFitMode.Contain => Stretch.Uniform,
            BackgroundFitMode.Center => Stretch.None,
            _ => Stretch.UniformToFill,
        };
        PreviewImageFront.Stretch = fitStretch;
        PreviewImageBack.Stretch = fitStretch;
    }

    private void RefreshInstallStatus()
    {
        InstallPathTextBox.Text = _installDirectory ?? string.Empty;
        var report = _patcher.Inspect(_installDirectory, _config);

        (string label, Color dotColor) = report.Status switch
        {
            PatchStatus.Active => (_strings.StatusActive, Color.FromRgb(0xA6, 0xE3, 0xA1)),
            PatchStatus.ResetAfterUpdate => (_strings.StatusResetAfterUpdate, Color.FromRgb(0xF9, 0xE2, 0xAF)),
            PatchStatus.Original => (_strings.StatusOriginal, Color.FromRgb(0x7A, 0xA2, 0xF7)),
            _ => (_strings.StatusNotFound, Color.FromRgb(0xF3, 0x8B, 0xA8)),
        };

        StatusPillText.Text = label;
        StatusPillBorder.ToolTip = report.AppVersion is null ? label : $"{label} • v{report.AppVersion}";
        StatusDot.Fill = new SolidColorBrush(dotColor);

        if (!report.IsValidInstall)
        {
            FuseDiagnosticText.Text = _strings.StatusNotFound;
        }
        else if (report.UsesUnpackedAppDirectory)
        {
            FuseDiagnosticText.Text = _strings.FuseStatusUnpackedExisting;
        }
        else if (report.FuseReport.BlocksAsarModification)
        {
            FuseDiagnosticText.Text = report.FuseReport.AllowsUnpackedAppFallback
                ? _strings.FuseStatusUnpackedFallback
                : _strings.FuseStatusBlocked;
        }
        else
        {
            FuseDiagnosticText.Text = _strings.FuseStatusOk;
        }
    }

    private void SelectPreset(PresetWallpaper preset)
    {
        _selectedSourceType = "preset";
        _selectedWallpaperId = preset.Id;
        _selectedImageBytes = preset.ImageBytes;
        _selectedImageExt = Path.GetExtension(preset.FileName);
        _selectedDisplayName = preset.DisplayName;
    }

    private bool TrySelectSavedEntry(SavedWallpaperEntry entry, bool applyEntrySettings)
    {
        string path = _library.GetStoredWallpaperPath(entry);
        if (!File.Exists(path))
        {
            return false;
        }

        _selectedSourceType = "saved";
        _selectedWallpaperId = entry.Id;
        _selectedImageBytes = File.ReadAllBytes(path);
        _selectedImageExt = Path.GetExtension(path);
        _selectedDisplayName = entry.OriginalFileName;

        if (applyEntrySettings)
        {
            _currentSettings = entry.Settings.Clone();
            SyncControlsFromSettings();
        }

        return true;
    }

    private void HandleCustomImageChosen(string filePath)
    {
        if (!WallpaperLibraryService.IsSupportedImageFile(filePath))
        {
            ShowFeedback(_strings.InvalidImageTypeWarning, isError: true);
            return;
        }

        try
        {
            var entry = _library.AddOrUpdateCustomWallpaper(_config, filePath, _currentSettings);
            TrySelectSavedEntry(entry, applyEntrySettings: false);
            _showingPresetsTab = false;
            ClearFeedback();
            RefreshAllViews();
        }
        catch (Exception ex)
        {
            ShowFeedback(ex.Message, isError: true);
        }
    }

    private async Task ExecutePatchAsync(bool launchAfter)
    {
        if (_selectedImageBytes is null || _selectedImageBytes.Length == 0)
        {
            ShowFeedback(_strings.SelectImageFirstWarning, isError: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(_installDirectory) || !AntigravityLocator.IsValidInstallDirectory(_installDirectory))
        {
            SettingsDrawer.Visibility = Visibility.Visible;
            ShowFeedback(_strings.InvalidInstallPathWarning, isError: true);
            return;
        }

        if (!await EnsureAntigravityClosedIfRunningAsync())
        {
            return;
        }

        SetActionButtonsEnabled(false);
        try
        {
            string targetDir = _installDirectory;
            byte[] bytes = _selectedImageBytes;
            string ext = _selectedImageExt;
            BackgroundSettings settingsSnapshot = _currentSettings.Clone();

            var result = await Task.Run(() => _patcher.ApplyPatch(targetDir, bytes, ext, settingsSnapshot));
            if (!result.Success)
            {
                ShowFeedback(result.Message, isError: true);
                await ShowModalAsync(ModernDialogKind.Error, _strings.ErrorTitle, result.Message, _strings.OkButton);
                return;
            }

            _config.AntigravityInstallPath = targetDir;
            _config.WasPatchEnabled = true;
            _config.ActiveSourceType = _selectedSourceType;
            _config.ActiveWallpaperId = _selectedWallpaperId;
            _config.CurrentSettings = settingsSnapshot;
            _config.LastPatchedAppVersion = AntigravityLocator.TryReadAppVersion(targetDir);
            _config.LastPatchedAsarSha256 = result.AppAsarSha256;

            if (string.Equals(_selectedSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
                _selectedWallpaperId is not null)
            {
                var entry = _config.SavedWallpapers.FirstOrDefault(w =>
                    string.Equals(w.Id, _selectedWallpaperId, StringComparison.OrdinalIgnoreCase));
                if (entry is not null)
                {
                    _library.TouchSavedWallpaper(_config, entry, settingsSnapshot);
                }
                else
                {
                    _library.SaveConfig(_config);
                }
            }
            else
            {
                _library.SaveConfig(_config);
            }

            RefreshAllViews();
            ShowFeedback(_strings.PatchSuccessMessage, isError: false);

            if (launchAfter)
            {
                AntigravityLocator.LaunchAntigravity(targetDir);
            }
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }

    private async Task ExecuteRestoreOriginalAsync()
    {
        if (string.IsNullOrWhiteSpace(_installDirectory) || !AntigravityLocator.IsValidInstallDirectory(_installDirectory))
        {
            SettingsDrawer.Visibility = Visibility.Visible;
            ShowFeedback(_strings.InvalidInstallPathWarning, isError: true);
            return;
        }

        var inspection = _patcher.Inspect(_installDirectory, _config);
        if (inspection.Status == PatchStatus.Original && !inspection.UsesUnpackedAppDirectory)
        {
            _config.WasPatchEnabled = false;
            _library.SaveConfig(_config);
            RefreshInstallStatus();
            ShowFeedback(_strings.RestoreNothingToDo, isError: false);
            await ShowModalAsync(
                ModernDialogKind.Info,
                _strings.InfoTitle,
                _strings.RestoreNothingToDo,
                _strings.OkButton);
            return;
        }

        bool confirmed = await ShowModalAsync(
            ModernDialogKind.Confirm,
            _strings.RestoreConfirmTitle,
            _strings.RestoreConfirmBody,
            _strings.RestoreConfirmButton,
            _strings.CancelButton);
        if (!confirmed)
        {
            return;
        }

        if (!await EnsureAntigravityClosedIfRunningAsync())
        {
            return;
        }

        SetActionButtonsEnabled(false);
        try
        {
            string targetDir = _installDirectory;
            var result = await Task.Run(() => _patcher.RestoreOriginal(targetDir));
            if (!result.Success)
            {
                ShowFeedback(result.Message, isError: true);
                await ShowModalAsync(ModernDialogKind.Error, _strings.ErrorTitle, result.Message, _strings.OkButton);
                return;
            }

            _config.WasPatchEnabled = false;
            _library.SaveConfig(_config);
            RefreshInstallStatus();
            ShowFeedback(_strings.RestoreSuccessMessage, isError: false);
        }
        finally
        {
            SetActionButtonsEnabled(true);
        }
    }

    private async Task<bool> EnsureAntigravityClosedIfRunningAsync()
    {
        if (string.IsNullOrWhiteSpace(_installDirectory) ||
            !AntigravityLocator.IsAntigravityRunning(_installDirectory))
        {
            return true;
        }

        bool confirmed = await ShowModalAsync(
            ModernDialogKind.Confirm,
            _strings.RunningProcessPromptTitle,
            _strings.RunningProcessPromptBody,
            _strings.ConfirmCloseAndApplyButton,
            _strings.CancelButton);

        if (!confirmed)
        {
            return false;
        }

        bool closed = await AntigravityLocator.CloseAntigravityAsync(_installDirectory, TimeSpan.FromSeconds(4));
        if (!closed)
        {
            ShowFeedback(_strings.CloseFailedError, isError: true);
            await ShowModalAsync(ModernDialogKind.Warning, _strings.WarningTitle, _strings.CloseFailedError, _strings.OkButton);
            return false;
        }

        return true;
    }

    private async Task<bool> ShowModalAsync(
        ModernDialogKind kind,
        string title,
        string message,
        string primaryButtonText,
        string? secondaryButtonText = null)
    {
        MainWorkspaceRoot.IsHitTestVisible = false;
        KeyboardNavigation.SetTabNavigation(MainWorkspaceRoot, KeyboardNavigationMode.None);
        try
        {
            return await ModalOverlay.ShowAsync(
                kind,
                title,
                message,
                primaryButtonText,
                secondaryButtonText,
                _strings.CloseTooltip);
        }
        finally
        {
            MainWorkspaceRoot.IsHitTestVisible = true;
            KeyboardNavigation.SetTabNavigation(MainWorkspaceRoot, KeyboardNavigationMode.Continue);
        }
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        ModalOverlay.TryHandleKeyDown(e);
    }

    private void SetActionButtonsEnabled(bool enabled)
    {
        ApplyAndLaunchButton.IsEnabled = enabled;
        ApplyOnlyButton.IsEnabled = enabled;
        RestoreOriginalButton.IsEnabled = enabled;
        BrowseFolderButton.IsEnabled = enabled;
    }

    private void UpdateSliderValueTexts()
    {
        OpacityValueText.Text = $"{_currentSettings.OpacityPercent}%";
        BlurValueText.Text = $"{_currentSettings.BlurPx} px";
    }

    private void UpdateFitButtonHighlights()
    {
        ApplySegmentStyle(FitCoverButton, _currentSettings.FitMode == BackgroundFitMode.Cover);
        ApplySegmentStyle(FitContainButton, _currentSettings.FitMode == BackgroundFitMode.Contain);
        ApplySegmentStyle(FitCenterButton, _currentSettings.FitMode == BackgroundFitMode.Center);
    }

    private static void ApplySegmentStyle(Button button, bool active)
    {
        button.Background = active ? ActivePillBg : InactiveTabBg;
        button.Foreground = active ? ActivePillFg : InactivePillFg;
    }

    private string FormatFitLabel(BackgroundFitMode fit) => fit switch
    {
        BackgroundFitMode.Contain => _strings.FitContain,
        BackgroundFitMode.Center => _strings.FitCenter,
        _ => _strings.FitCover,
    };

    private void ShowFeedback(string message, bool isError)
    {
        FeedbackMessageText.Text = message;
        FeedbackMessageText.Foreground = new SolidColorBrush(
            isError ? Color.FromRgb(0xF3, 0x8B, 0xA8) : Color.FromRgb(0xA6, 0xE3, 0xA1));
        FeedbackMessageText.Visibility = Visibility.Visible;
    }

    private void ClearFeedback()
    {
        FeedbackMessageText.Text = string.Empty;
        FeedbackMessageText.Visibility = Visibility.Collapsed;
    }

    private static BitmapSource LoadBitmapFromBytes(byte[] bytes, int decodePixelWidth)
    {
        using var ms = new MemoryStream(bytes);
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.DecodePixelWidth = decodePixelWidth;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static BitmapSource LoadBitmapFromFileWithoutLock(string filePath, int decodePixelWidth)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        return LoadBitmapFromBytes(bytes, decodePixelWidth);
    }

    // === UI Event Handlers ===

    private void OnGalleryViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        double availWidth = e.NewSize.Width;
        if (availWidth <= 0)
        {
            return;
        }

        double usableWidth = Math.Max(220.0, availWidth - 14.0);
        int columns = usableWidth switch
        {
            >= 980 => 5,
            >= 740 => 4,
            >= 530 => 3,
            _ => 2,
        };

        double cardWidth = Math.Max(110.0, (usableWidth / columns) - 8.0);
        double cardHeight = Math.Clamp(Math.Round(cardWidth * 9.0 / 16.0), 86.0, 210.0);

        GalleryColumns = columns;
        GalleryCardHeight = cardHeight;
    }

    private void OnToggleSettingsDrawerClick(object sender, RoutedEventArgs e)
    {
        if (SettingsDrawer.Visibility == Visibility.Visible)
        {
            SettingsDrawer.Visibility = Visibility.Collapsed;
        }
        else
        {
            SettingsDrawer.Visibility = Visibility.Visible;
            AnimateFade(SettingsDrawer, 0.0, 1.0, 150);
        }
    }

    private void OnLanguageTrClick(object sender, RoutedEventArgs e)
    {
        _strings = UiStrings.Turkish;
        _config.Language = "tr";
        _library.SaveConfig(_config);
        ApplyLocalization();
        RefreshAllViews();
    }

    private void OnLanguageEnClick(object sender, RoutedEventArgs e)
    {
        _strings = UiStrings.English;
        _config.Language = "en";
        _library.SaveConfig(_config);
        ApplyLocalization();
        RefreshAllViews();
    }

    private void OnPresetsTabClick(object sender, RoutedEventArgs e)
    {
        if (_showingPresetsTab)
        {
            return;
        }

        _showingPresetsTab = true;
        RefreshGalleryTabs(animate: true);
    }

    private void OnSavedTabClick(object sender, RoutedEventArgs e)
    {
        if (!_showingPresetsTab)
        {
            return;
        }

        _showingPresetsTab = false;
        RefreshGalleryTabs(animate: true);
    }

    private void OnCategoryChipClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string key } &&
            !string.Equals(_selectedCategoryKey, key, StringComparison.OrdinalIgnoreCase))
        {
            _selectedCategoryKey = key;
            RefreshCategoryChips();
            RefreshPresetsGallery();
            AnimateFade(PresetsItemsControl, 0.35, 1.0, 150);
        }
    }

    private void OnDropZoneDragEnter(object sender, DragEventArgs e)
    {
        if (HasDroppedSupportedImage(e.Data, out _))
        {
            e.Effects = DragDropEffects.Copy;
            AnimateDropZoneState(
                stroke: Color.FromRgb(0x7A, 0xA2, 0xF7),
                background: Color.FromRgb(0x18, 0x1E, 0x30),
                iconBackground: Color.FromRgb(0x23, 0x2C, 0x45),
                scale: 1.015,
                milliseconds: 140);
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void OnDropZoneDragOver(object sender, DragEventArgs e)
    {
        e.Effects = HasDroppedSupportedImage(e.Data, out _) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDropZoneDragLeave(object sender, DragEventArgs e)
    {
        ResetDropZoneAppearance();
    }

    private void OnDropZoneDrop(object sender, DragEventArgs e)
    {
        ResetDropZoneAppearance();
        if (HasDroppedSupportedImage(e.Data, out string? filePath) && filePath is not null)
        {
            HandleCustomImageChosen(filePath);
        }
        else
        {
            ShowFeedback(_strings.InvalidImageTypeWarning, isError: true);
        }

        e.Handled = true;
    }

    private void ResetDropZoneAppearance()
    {
        AnimateDropZoneState(
            stroke: Color.FromRgb(0x2D, 0x33, 0x46),
            background: Color.FromRgb(0x13, 0x16, 0x20),
            iconBackground: Color.FromRgb(0x1A, 0x1F, 0x2E),
            scale: 1.0,
            milliseconds: 160);
    }

    private void AnimateDropZoneState(Color stroke, Color background, Color iconBackground, double scale, int milliseconds)
    {
        var duration = TimeSpan.FromMilliseconds(milliseconds);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        DropZoneStrokeBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(stroke, duration) { EasingFunction = ease });
        DropZoneBgBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(background, duration) { EasingFunction = ease });
        DropZoneIconBgBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(iconBackground, duration) { EasingFunction = ease });
        DropZoneScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
        DropZoneScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(scale, duration) { EasingFunction = ease });
    }

    private static void AnimateFade(UIElement element, double fromOpacity, double toOpacity, int milliseconds)
    {
        var anim = new DoubleAnimation(fromOpacity, toOpacity, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        element.BeginAnimation(OpacityProperty, anim);
    }

    private static void AnimateTranslateY(TranslateTransform transform, double fromY, double toY, int milliseconds)
    {
        var anim = new DoubleAnimation(fromY, toY, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        transform.BeginAnimation(TranslateTransform.YProperty, anim);
    }

    private static bool HasDroppedSupportedImage(IDataObject data, out string? supportedFilePath)
    {
        supportedFilePath = null;
        if (!data.GetDataPresent(DataFormats.FileDrop))
        {
            return false;
        }

        if (data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0)
        {
            return false;
        }

        supportedFilePath = files.FirstOrDefault(WallpaperLibraryService.IsSupportedImageFile);
        return supportedFilePath is not null;
    }

    private void OnDropZoneMouseClick(object sender, MouseButtonEventArgs e)
    {
        if (BrowseFileButton.IsMouseOver)
        {
            return;
        }

        OpenImageFilePicker();
    }

    private void OnBrowseFileClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        OpenImageFilePicker();
    }

    private void OpenImageFilePicker()
    {
        var dialog = new OpenFileDialog
        {
            Filter = _strings.ImageFilterLabel,
            Multiselect = false,
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) == true)
        {
            HandleCustomImageChosen(dialog.FileName);
        }
    }

    private void OnPresetCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PresetGalleryItem item })
        {
            SelectPreset(item.Preset);
            ClearFeedback();
            UpdateGallerySelectionStates();
            RefreshLivePreview();
        }
    }

    private void OnSavedCardClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SavedGalleryItem item })
        {
            if (TrySelectSavedEntry(item.Entry, applyEntrySettings: true))
            {
                ClearFeedback();
                UpdateGallerySelectionStates();
                RefreshLivePreview();
            }
        }
    }

    private void OnDeleteSavedClick(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is not FrameworkElement { Tag: string entryId })
        {
            return;
        }

        bool deletingSelected = string.Equals(_selectedSourceType, "saved", StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(_selectedWallpaperId, entryId, StringComparison.OrdinalIgnoreCase);

        if (_library.RemoveSavedWallpaper(_config, entryId))
        {
            if (deletingSelected)
            {
                if (_config.SavedWallpapers.Count > 0)
                {
                    TrySelectSavedEntry(_config.SavedWallpapers[0], applyEntrySettings: true);
                }
                else if (_presets.Count > 0)
                {
                    SelectPreset(_presets[0]);
                }
            }

            RefreshAllViews();
        }
    }

    private void OnOpacitySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingUi || _currentSettings is null || OpacityValueText is null || PreviewDimOverlay is null)
        {
            return;
        }

        _currentSettings.OpacityPercent = (int)Math.Round(e.NewValue);
        UpdateSliderValueTexts();
        RefreshLivePreview();
    }

    private void OnBlurSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isSyncingUi || _currentSettings is null || BlurValueText is null || PreviewBlurEffect is null)
        {
            return;
        }

        _currentSettings.BlurPx = (int)Math.Round(e.NewValue);
        UpdateSliderValueTexts();
        RefreshLivePreview();
    }

    private void OnFitCoverClick(object sender, RoutedEventArgs e) => SetFitMode(BackgroundFitMode.Cover);
    private void OnFitContainClick(object sender, RoutedEventArgs e) => SetFitMode(BackgroundFitMode.Contain);
    private void OnFitCenterClick(object sender, RoutedEventArgs e) => SetFitMode(BackgroundFitMode.Center);

    private void SetFitMode(BackgroundFitMode mode)
    {
        _currentSettings.FitMode = mode;
        UpdateFitButtonHighlights();
        RefreshLivePreview();
    }

    private void OnBrowseFolderClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = _strings.FolderDialogTitle,
            InitialDirectory = _installDirectory ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        };

        if (dialog.ShowDialog(this) == true)
        {
            if (!AntigravityLocator.IsValidInstallDirectory(dialog.FolderName))
            {
                ShowFeedback(_strings.InvalidInstallPathWarning, isError: true);
                return;
            }

            _installDirectory = Path.GetFullPath(dialog.FolderName);
            _config.AntigravityInstallPath = _installDirectory;
            _library.SaveConfig(_config);
            ClearFeedback();
            RefreshInstallStatus();
        }
    }

    private void OnAutoRestoreChanged(object sender, RoutedEventArgs e)
    {
        if (_isSyncingUi || _config is null || AutoRestoreCheckBox is null)
        {
            return;
        }

        bool enabled = AutoRestoreCheckBox.IsChecked == true;
        _config.AutoRestoreOnStartup = enabled;
        _library.SaveConfig(_config);
        StartupRegistrationService.SetEnabled(enabled);
    }

    private async void OnApplyAndLaunchClick(object sender, RoutedEventArgs e) =>
        await ExecutePatchAsync(launchAfter: true);

    private async void OnApplyOnlyClick(object sender, RoutedEventArgs e) =>
        await ExecutePatchAsync(launchAfter: false);

    private async void OnRestoreOriginalClick(object sender, RoutedEventArgs e) =>
        await ExecuteRestoreOriginalAsync();
}
