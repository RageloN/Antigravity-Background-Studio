<div align="center">

# Antigravity Background Studio

**Antigravity** masaüstü uygulamasının arka planını saniyeler içinde özelleştirmenizi sağlayan, sıfır harici bağımlılıklı, tek dosya (`.exe`) Windows (.NET 8 + WPF) masaüstü aracı.

*A lightweight, zero-dependency, single-file Windows (.NET 8 + WPF) desktop tool to customize the **Antigravity** desktop app's background cleanly and safely.*

<p>
  <img src="https://img.shields.io/badge/Platform-Windows%2010%2F11-0078D6?style=for-the-badge&logo=windows&logoColor=white" alt="Windows" />
  <img src="https://img.shields.io/badge/.NET-8.0%20WPF-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 8 WPF" />
  <img src="https://img.shields.io/github/v/release/RageloN/Antigravity-Background-Studio?style=for-the-badge&color=A6E3A1&label=Release" alt="Latest Release" />
  <img src="https://img.shields.io/badge/License-MIT-F9E2AF?style=for-the-badge" alt="MIT License" />
</p>

<p>
  <a href="https://github.com/RageloN/Antigravity-Background-Studio/releases/latest">
    <img src="https://img.shields.io/badge/Download%20%2F%20%C4%B0ndir-Latest%20Release%20(.exe)-89B4FA?style=for-the-badge&logo=github&logoColor=white" alt="Download Latest Release" />
  </a>
</p>

<p>
  <a href="#-türkçe-tr">🇹🇷 Türkçe Dokümantasyon</a> •
  <a href="#-english-en">🇺🇸 English Documentation</a>
</p>

</div>

---

## 🖼️ Ekran Görüntüleri / Screenshots

### Uygulama Arayüzü / App Interface

<table>
  <tr>
    <td align="center" width="50%">
      <b>🇹🇷 Türkçe Arayüz</b><br/><br/>
      <img src="TR_ARAYUZ_LINKI" alt="Antigravity Background Studio - TR" />
    </td>
    <td align="center" width="50%">
      <b>🇺🇸 English Interface</b><br/><br/>
      <img src="EN_ARAYUZ_LINKI" alt="Antigravity Background Studio - EN" />
    </td>
  </tr>
</table>

### Antigravity İçi Görünüm / Inside Antigravity

<p align="center">
  <img src="ANTIGRAVITY_ICI_LINKI" alt="Inside Antigravity" width="100%" />
</p>

---<img width="1918" height="1028" alt="3" src="https://github.com/user-attachments/assets/7ff9d0d4-4152-4bc8-a493-a8ddf7d55f59" />
<img width="1018" height="686" alt="2" src="https://github.com/user-attachments/assets/838bba58-a2a0-48ae-9490-2f5d1a96b3d8" />
<img width="1018" height="682" alt="1" src="https://github.com/user-attachments/assets/f71c8dda-7831-4962-aced-04e6da00fc69" />


## 🇹🇷 Türkçe (TR)

### Bu Proje Ne İşe Yarar?
**Antigravity** masaüstü uygulaması varsayılan olarak koyu/sade tek renk bir arayüz kullanır ve arka plan görseli seçmek için dahili bir ayar sunmaz. **Antigravity Background Studio**, Node.js, Python veya harici araç kurulumuna gerek kalmadan Antigravity'nin paketlenmiş Electron arşivini (`resources\app.asar`) kendi yerel C# ASAR motoruyla güvenli şekilde günceller; böylece uygulamanın sol menü, üst çubuk ve ana çalışma alanı dahil tüm yüzeyine kendi seçtiğiniz duvar kağıdını uygulamanızı sağlar.

### Öne Çıkan Özellikler
- **Sade ve Sezgisel Arayüz:** Tek ekranda sürükle-bırak alanı, kategorili hazır galeri, canlı önizleme ve temel görünüm ayarları. Kurulum yolu ve teknik bilgiler yalnızca `⚙` simgesine tıklandığında açılır.
- **Sürükle ve Bırak + Kayıtlı Geçmiş:** `.png`, `.jpg`, `.jpeg` ve `.webp` görsellerini sürükleyip bırakın ya da **Seç** ile yükleyin. Eklediğiniz tüm görseller SHA-256 içerik özetiyle tekilleştirilerek `%AppData%\AntigravityBackgroundStudio\SavedWallpapers\` klasöründe ve ayarlarıyla birlikte `config.json` içinde saklanır. Orijinal dosyayı bilgisayarınızdan silseniz bile **Kayıtlılar** sekmesinden tek tıkla geri dönebilir veya `×` ile silebilirsiniz.
- **Kategorili 17 Hazır Duvar Kağıdı (`Assets/Presets/`):** `Sade`, `Anime`, `Soyut`, `Doğa`, `Uzay` ve `Araba` kategorilerinde `1920x1080` çözünürlüklü 17 hazır arka plan doğrudan `.exe` içine gömülüdür.
- **Gerçek Zamanlı Canlı Önizleme ve Ayarlar:**
  - **Karartma (`%0–%95`, varsayılan `%82`):** Metin ve kod bloklarının her duvar kağıdında okunabilir kalmasını sağlar.
  - **Bulanıklık (`0–20 px`, varsayılan `4 px`):** Arka planı yumuşatarak odaklanmayı kolaylaştırır.
  - **Yerleşim:** `Kapla`, `Sığdır`, `Ortala`.
- **Güvenli Yedekleme ve Tek Tıkla Geri Dönüş:**
  - İlk yama öncesinde dokunulmamış `resources\app.asar.bak` yedeğini otomatik alır; yamalanmış bir arşivi asla orijinal yedeğin üzerine yazmaz.
  - Antigravity açıksa dosya kilidi hatasını önlemek için kapatıp yeniden başlatmayı teklif eder.
  - **Orijinale Dön** ile her zaman ilk haline döner.
- **Güncelleme Koruması (`--reapply-silent`):** Antigravity güncellendiğinde arka plan sıfırlanırsa bunu algılar; **Güncelleme sonrası otomatik geri yükle** anahtarı açıksa Windows başlangıcında arka planınızı sessizce geri uygular.
- **Çift Dil Desteği (`TR / EN`):** Varsayılan Türkçe arayüz, sağ üstten tek tıkla İngilizceye geçiş.

### Nasıl Kullanılır?
1. [AntigravityBackgroundStudio.exe](AntigravityBackgroundStudio.exe) dosyasını çalıştırın (kurulum veya ek runtime gerektirmez).
2. **Hazır** sekmesinden bir kategori/duvar kağıdı seçin veya kendi fotoğrafınızı üstteki alana sürükleyip bırakın.
3. Sağ taraftaki canlı önizlemeden **Karartma**, **Bulanıklık** ve **Yerleşim** ayarlarını yapın.
4. **Uygula ve Başlat** butonuna tıklayın (Antigravity o sırada açıksa onayınızla güvenli şekilde kapatılıp arka plan uygulanır ve yeniden başlatılır).
5. Eski haline dönmek istediğinizde **Orijinale Dön** butonunu kullanın.

### Teknik Mimari ve Güvenlik
- **Yerel C# ASAR Motoru:** Chromium Pickle başlığı, 4 bayt hizalı JSON dosya tablosu, 4 MiB bloklu SHA-256 bütünlük doğrulaması ve atomik dosya yazımı (`AsarArchive`).
- **Electron Fuse Denetimi:** `Antigravity.exe` içindeki `EnableEmbeddedAsarIntegrityValidation` ve `OnlyLoadAppFromAsar` bayraklarını okur; gerekmesi durumunda otomatik `resources\app\` (unpacked) geri dönüş modunu destekler.
- **İzole Yama:** `resources\app.asar` içindeki `dist/utils.js` (veya klasik CSS/HTML kurulumlarında ilgili stil/sayfa dosyası) yalnızca `/* AG-BG-START */ ... /* AG-BG-END */` işaretleri arasına güvenli `insertCSS(..., { cssOrigin: 'user' })` kancası eklenerek güncellenir. Antigravity'nin dahili tarayıcı görünümü (`[data-browser-hole]`) bozulmaz.

### Kaynak Koddan Derleme ve Özel Hazır Fotoğraf Ekleme
Gereksinim: Windows üzerinde **.NET 8 SDK**.

- **Yeni hazır arka plan eklemek için:** `.png`, `.jpg`, `.jpeg` veya `.webp` görsellerini `Assets/Presets/<KategoriAdı>/` klasörüne koyun (örneğin `Assets/Presets/Anime/`). Alt klasör adları uygulamada otomatik olarak kategori filtresi olur.
- **Test ve tek dosya `.exe` üretimi:**
  ```powershell
  # Birim testlerini çalıştır ve tek dosya AntigravityBackgroundStudio.exe üret
  .\build.ps1 -CleanBuildCache

  # Mevcut Antigravity kurulumunu dosya değiştirmeden kontrol et (salt okunur)
  .\AntigravityBackgroundStudio.exe --dry-run
  ```

---

## 🇺🇸 English (EN)

### What Does This Project Do?
The **Antigravity** desktop app uses a solid dark interface by default and does not offer a built-in wallpaper setting. **Antigravity Background Studio** lets you customize the entire Antigravity workspace—including the sidebar, top bar, and main chat/agent surface—using your own images or built-in wallpapers, packaged as a standalone single-file `.exe` with **zero external runtime dependencies** (no Node.js, Python, or `npx asar` required).

### Key Features
- **Minimal, Clutter-Free UI:** Clean single-window layout with a drag-and-drop bar, categorized preset gallery, realistic live preview, and essential sliders. Install path & fuse diagnostics stay tucked away behind the `⚙` icon unless needed.
- **Drag-and-Drop & Persistent History:** Drop or pick `.png`, `.jpg`, `.jpeg`, or `.webp` images. Custom images are deduplicated by SHA-256 content hash inside `%AppData%\AntigravityBackgroundStudio\SavedWallpapers\` with per-wallpaper dimming/blur/fit metadata stored in `config.json`. Switch back to any previous photo in one click—even if you deleted the original file—or remove items with the hover `×` button.
- **17 Categorized 1080p Presets (`Assets/Presets/`):** Embedded directly into the `.exe` across `Minimal` (`Sade`), `Anime`, `Abstract` (`Soyut`), `Nature` (`Doğa`), `Space` (`Uzay`), and `Cars` (`Araba`).
- **Live Interactive Preview & Controls:**
  - **Dimming (`0%–95%`, default `82%`):** Keeps foreground text and code crisp over any wallpaper.
  - **Blur (`0–20 px`, default `4 px`):** Softens background details for distraction-free coding.
  - **Fit Mode:** `Cover`, `Contain`, `Center`.
- **Backup Safety & One-Click Restore:**
  - Automatically backs up the untouched original archive to `resources\app.asar.bak` before patching (never overwriting a clean backup with a patched archive).
  - Detects running `Antigravity` processes and prompts to close them cleanly before patching to avoid file locks.
  - One-click **Restore** button reverts Antigravity cleanly.
- **Update Recovery (`--reapply-silent`):** Detects when an Antigravity auto-update overwrites `app.asar` and, when **Auto-restore after updates** is toggled on, silently reapplies your active wallpaper at Windows startup.
- **Bilingual UI (`TR / EN`):** Turkish by default with an instant top-right toggle to English.

### How to Use
1. Launch `AntigravityBackgroundStudio.exe` (no installation or extra runtimes needed).
2. Pick a wallpaper from **Presets** (filterable by category) or drag & drop your own image into the upload zone.
3. Fine-tune **Dimming**, **Blur**, and **Fit** while watching the live Antigravity mockup preview.
4. Click **Apply & Launch** (if Antigravity is running, confirm the clean restart prompt).
5. Click **Restore** anytime to revert to Antigravity's original appearance.

### Architecture & Safety
- **Native C# ASAR Engine (`AsarArchive`):** Pure managed Chromium Pickle header + 4-byte aligned JSON file table + 4 MiB block SHA-256 integrity hashing + atomic temp-file writes.
- **Electron Fuse Inspection:** Inspects `Antigravity.exe` for `EnableEmbeddedAsarIntegrityValidation` and `OnlyLoadAppFromAsar`, supporting direct `app.asar` patching as well as automatic `resources\app\` unpacked fallback when applicable.
- **Isolated Patching:** Injects a self-contained `insertCSS(..., { cssOrigin: 'user' })` hook into `dist/utils.js` (or classic `.css`/`.html` targets in fallback builds) strictly inside `/* AG-BG-START */ ... /* AG-BG-END */` markers while preserving Antigravity's native `[data-browser-hole]` browser views.

### Building from Source & Adding Custom Presets
Requires **.NET 8 SDK** on Windows.

- Drop `.png`, `.jpg`, `.jpeg`, or `.webp` files into category subfolders under `Assets/Presets/<Category>/` (e.g. `Assets/Presets/Anime/`). Subfolder names automatically become category filter pills.
- Run unit tests and build the standalone single-file `.exe`:
  ```powershell
  .\build.ps1 -CleanBuildCache

  # Non-destructive inspection against your local Antigravity installation
  .\AntigravityBackgroundStudio.exe --dry-run
  ```

---

### License
Distributed under the [MIT License](LICENSE).
