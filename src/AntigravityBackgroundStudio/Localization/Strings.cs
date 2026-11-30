namespace AntigravityBackgroundStudio.Localization;

/// <summary>
/// Clean, minimal Turkish (default) and English string provider.
/// </summary>
public sealed class UiStrings
{
    public static UiStrings Turkish { get; } = new()
    {
        LanguageCode = "tr",
        AppTitle = "Antigravity Background Studio",
        DropTitle = "Fotoğrafını buraya sürükle veya seç",
        BrowseFileButton = "Seç",
        TabPresets = "Hazır",
        TabSaved = "Kayıtlılar",
        CategoryAll = "Tümü",
        EmptySavedTitle = "Henüz kayıtlı fotoğraf yok",
        EmptySavedHint = "Eklediğin fotoğraflar burada saklanır.",
        OpacityLabel = "Karartma",
        BlurLabel = "Bulanıklık",
        FitLabel = "Yerleşim",
        FitCover = "Kapla",
        FitContain = "Sığdır",
        FitCenter = "Ortala",
        InstallPathLabel = "Antigravity Klasörü",
        BrowseFolderButton = "Gözat",
        SettingsTooltip = "Klasör ve teknik bilgi",
        AutoRestoreToggle = "Güncelleme sonrası otomatik geri yükle",
        ApplyAndLaunchButton = "Uygula ve Başlat",
        ApplyOnlyButton = "Uygula",
        RestoreOriginalButton = "Orijinale Dön",
        StatusActive = "Aktif",
        StatusResetAfterUpdate = "Sıfırlandı",
        StatusOriginal = "Orijinal",
        StatusNotFound = "Bulunamadı",
        DeleteTooltip = "Sil",
        SelectImageFirstWarning = "Önce bir fotoğraf seçin.",
        InvalidInstallPathWarning = "Geçerli bir Antigravity klasörü seçilmedi.",
        InvalidImageTypeWarning = "Yalnızca PNG, JPG, JPEG veya WEBP desteklenir.",
        RunningProcessPromptTitle = "Antigravity Açık",
        RunningProcessPromptBody = "Değişikliği uygulamak için Antigravity kapatılıp işlem yapılsın mı?",
        CloseFailedError = "Antigravity kapatılamadı. Lütfen açık pencereleri kapatıp tekrar deneyin.",
        PatchSuccessMessage = "Uygulandı!",
        RestoreSuccessMessage = "Orijinal haline döndürüldü.",
        RestoreNothingToDo = "Zaten orijinal durumunda.",
        ErrorTitle = "Hata",
        WarningTitle = "Uyarı",
        InfoTitle = "Bilgi",
        OkButton = "Tamam",
        CancelButton = "İptal",
        CloseTooltip = "Kapat",
        ConfirmCloseAndApplyButton = "Kapat ve Devam Et",
        RestoreConfirmTitle = "Orijinale Dön",
        RestoreConfirmBody = "Antigravity arka plan yaması kaldırılacak ve uygulama orijinal görünümüne döndürülecek. Devam etmek istiyor musunuz?",
        RestoreConfirmButton = "Orijinale Dön",
        MockupGreeting = "Tekrar hoş geldin",
        MockupComposer = "Herhangi bir şey sor...",
        ImageFilterLabel = "Görseller (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
        FolderDialogTitle = "Antigravity kurulum klasörünü seçin",
        FuseStatusOk = "ASAR Hazır",
        FuseStatusUnpackedFallback = "Unpacked Mod",
        FuseStatusUnpackedExisting = "Unpacked",
        FuseStatusBlocked = "Kilitli",
    };

    public static UiStrings English { get; } = new()
    {
        LanguageCode = "en",
        AppTitle = "Antigravity Background Studio",
        DropTitle = "Drag and drop a photo or browse",
        BrowseFileButton = "Browse",
        TabPresets = "Presets",
        TabSaved = "Saved",
        CategoryAll = "All",
        EmptySavedTitle = "No saved photos yet",
        EmptySavedHint = "Photos you add are kept here.",
        OpacityLabel = "Dimming",
        BlurLabel = "Blur",
        FitLabel = "Fit",
        FitCover = "Cover",
        FitContain = "Contain",
        FitCenter = "Center",
        InstallPathLabel = "Antigravity Folder",
        BrowseFolderButton = "Browse",
        SettingsTooltip = "Install path & info",
        AutoRestoreToggle = "Auto-restore after updates",
        ApplyAndLaunchButton = "Apply & Launch",
        ApplyOnlyButton = "Apply",
        RestoreOriginalButton = "Restore",
        StatusActive = "Active",
        StatusResetAfterUpdate = "Reset",
        StatusOriginal = "Original",
        StatusNotFound = "Not Found",
        DeleteTooltip = "Remove",
        SelectImageFirstWarning = "Select a photo first.",
        InvalidInstallPathWarning = "Valid Antigravity folder not found.",
        InvalidImageTypeWarning = "Only PNG, JPG, JPEG, or WEBP is supported.",
        RunningProcessPromptTitle = "Antigravity Is Running",
        RunningProcessPromptBody = "Close Antigravity cleanly to apply the background?",
        CloseFailedError = "Could not close Antigravity. Please close it manually and retry.",
        PatchSuccessMessage = "Applied!",
        RestoreSuccessMessage = "Restored to original.",
        RestoreNothingToDo = "Already original.",
        ErrorTitle = "Error",
        WarningTitle = "Warning",
        InfoTitle = "Info",
        OkButton = "OK",
        CancelButton = "Cancel",
        CloseTooltip = "Close",
        ConfirmCloseAndApplyButton = "Close & Continue",
        RestoreConfirmTitle = "Restore Original",
        RestoreConfirmBody = "The Antigravity background patch will be removed and the app will revert to its original appearance. Do you want to continue?",
        RestoreConfirmButton = "Restore",
        MockupGreeting = "Good to see you",
        MockupComposer = "Ask anything...",
        ImageFilterLabel = "Images (*.png;*.jpg;*.jpeg;*.webp)|*.png;*.jpg;*.jpeg;*.webp",
        FolderDialogTitle = "Select Antigravity installation folder",
        FuseStatusOk = "ASAR Ready",
        FuseStatusUnpackedFallback = "Unpacked Fallback",
        FuseStatusUnpackedExisting = "Unpacked",
        FuseStatusBlocked = "Fuse Locked",
    };

    public static UiStrings ForLanguage(string? code) =>
        string.Equals(code, "en", StringComparison.OrdinalIgnoreCase) ? English : Turkish;

    public required string LanguageCode { get; init; }
    public required string AppTitle { get; init; }
    public required string DropTitle { get; init; }
    public required string BrowseFileButton { get; init; }
    public required string TabPresets { get; init; }
    public required string TabSaved { get; init; }
    public required string CategoryAll { get; init; }
    public required string EmptySavedTitle { get; init; }
    public required string EmptySavedHint { get; init; }
    public required string OpacityLabel { get; init; }
    public required string BlurLabel { get; init; }
    public required string FitLabel { get; init; }
    public required string FitCover { get; init; }
    public required string FitContain { get; init; }
    public required string FitCenter { get; init; }
    public required string InstallPathLabel { get; init; }
    public required string BrowseFolderButton { get; init; }
    public required string SettingsTooltip { get; init; }
    public required string AutoRestoreToggle { get; init; }
    public required string ApplyAndLaunchButton { get; init; }
    public required string ApplyOnlyButton { get; init; }
    public required string RestoreOriginalButton { get; init; }
    public required string StatusActive { get; init; }
    public required string StatusResetAfterUpdate { get; init; }
    public required string StatusOriginal { get; init; }
    public required string StatusNotFound { get; init; }
    public required string DeleteTooltip { get; init; }
    public required string SelectImageFirstWarning { get; init; }
    public required string InvalidInstallPathWarning { get; init; }
    public required string InvalidImageTypeWarning { get; init; }
    public required string RunningProcessPromptTitle { get; init; }
    public required string RunningProcessPromptBody { get; init; }
    public required string CloseFailedError { get; init; }
    public required string PatchSuccessMessage { get; init; }
    public required string RestoreSuccessMessage { get; init; }
    public required string RestoreNothingToDo { get; init; }
    public required string ErrorTitle { get; init; }
    public required string WarningTitle { get; init; }
    public required string InfoTitle { get; init; }
    public required string OkButton { get; init; }
    public required string CancelButton { get; init; }
    public required string CloseTooltip { get; init; }
    public required string ConfirmCloseAndApplyButton { get; init; }
    public required string RestoreConfirmTitle { get; init; }
    public required string RestoreConfirmBody { get; init; }
    public required string RestoreConfirmButton { get; init; }
    public required string MockupGreeting { get; init; }
    public required string MockupComposer { get; init; }
    public required string ImageFilterLabel { get; init; }
    public required string FolderDialogTitle { get; init; }
    public required string FuseStatusOk { get; init; }
    public required string FuseStatusUnpackedFallback { get; init; }
    public required string FuseStatusUnpackedExisting { get; init; }
    public required string FuseStatusBlocked { get; init; }
}
