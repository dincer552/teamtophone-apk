# TeamToPhone

Bu bilgisayardaki **Microsoft Teams (yeni Teams)** sohbetlerini telefondan görmek için masaüstü ajanı + Android uygulaması.

- **Masaüstü ajanı (`dist/TeamToPhone.exe`)**: Bu bilgisayardaki Teams önbelleğini (WebView2 IndexedDB) okur, yerel ağda küçük bir HTTP sunucusu açar ve mobil uyumlu bir web arayüzü sunar.
- **Telefon uygulaması (`dist/TeamToPhone.apk`)**: Android WebView tabanlı küçük bir kabuktur. Sunucu adresi ve giriş anahtarı (token) girilir; sohbet listesi ve mesajlar gösterilir.

Salt okunurdur: mesaj gönderilemez, Teams verisine yazılmaz. Veriler bilgisayardan dışarı (internete) çıkmaz; yalnızca aynı yerel ağdaki telefonun tarayıcısına/uygulamasına sunulur ve token ile korunur.

## Güvenlik notu

Mevcut sürüm yerel ağda şifresiz HTTP kullanır ve giriş anahtarını URL parametresiyle gönderir. Yalnızca güvendiğiniz özel ağda deneyin. Şirket ağı veya internet üzerinden erişim için TLS ve güvenli kimlik doğrulama tamamlanmadan portu internete açmayın. Ayrı ağlar için relay mevcut sürümde yoktur. Host deposundaki [QODER_TASK.md](https://github.com/dincer552/teamstophone-host/blob/main/QODER_TASK.md) güvenli bağlantı denetimi planını içerir.

## Kurulum

### 1) Bilgisayar (Windows)

1. `dist/TeamToPhone.exe` dosyasını çalıştırın. Ek bir kurulum gerekmez (.NET Framework 4.x Windows ile birlikte gelir).
2. Microsoft Teams açık ve oturum açık olmalıdır (sohbetler önbelleğe geldikçe otomatik yenilenir; ajan 8 saniyede bir değişiklikleri kontrol eder).
3. Pencere size şunları gösterir:
   - **Adres**: örn. `http://10.90.33.118:5088`
   - **Giriş anahtarı (token)**: örn. `uxafnyjk` (ilk çalıştırmada üretilir, `%LOCALAPPDATA%\TeamToPhone\config.ini` dosyasında saklanır)
4. İlk çalıştırmada Windows güvenlik duvarı sorarsa **Özel ağlar** için izin verin. Soru görünmediyse veya telefon "Sunucuya bağlanılamadı" diyorsa `add-firewall-rule.bat` dosyasına sağ tıklayıp **Yönetici olarak çalıştır** ile gelen bağlantılara izin veren kuralı ekleyin. Ajan gelen istekleri `%LOCALAPPDATA%\TeamToPhone\access.log` dosyasına yazar; telefon bağlandığında orada telefonun IP'siyle satırlar görünür.
5. Dilerseniz "Tarayıcıda Aç" ile arayüzü bilgisayarın tarayıcısında da kullanabilirsiniz (`http://127.0.0.1:5088/?t=token`).

### 2) Telefon (Android)

1. `dist/TeamToPhone.apk` dosyasını telefona kopyalayıp kurun (bilinmeyen kaynaklardan yüklemeye izin verin).
2. Uygulamayı açın, bilgisayar penceresindeki **Sunucu adresi** ve **Giriş anahtarı** alanlarını girin, **Bağlan**'a dokunun.
3. Telefon bilgisayarla aynı Wi-Fi ağında olmalıdır.
4. Sonradan sunucuyu değiştirmek için sohbet listesinin sağ üstündeki dişli simgesine dokunun.

APK, build-tools r34 / platform android-35 ile derlenmiştir: minSdk 21 (Android 5.0+), targetSdk 34.

## Ne görünür?

- Sohbetteki metin mesajları (HTML biçimiyle: paragraf, tablo, bağlantı, liste, mention), dosya ekleri (SharePoint/OneDrive bağlantıları), resimler (yüklenemezse "Resim (açmak için dokun)" bağlantısı).
- Sohbet listesi: kişi/grup adı, son mesaj önizlemesi, saat, mesaj sayısı; arama kutusu ile filtre.
- Sohbet ekranında "Daha eski mesajlar" ile geçmişe doğru sayfalama; yeni mesajlar 4 saniyede bir otomatik gelir.
- Toplantı sohbetleri (mesaj içerenler) ve kanal (Space) kayıtları.
- Sistem/etkinlik kayıtları (arama, üye eklendi, konu değişti vb.) listelenmez.

## Nasıl çalışır? (teknik)

- Kaynak: `%LOCALAPPDATA%\Packages\MSTeams_8wekyb3d8bbwe\LocalCache\Microsoft\MSTeams\EBWebView\WV2Profile_*\IndexedDB\https_teams.microsoft.com_0.indexeddb.leveldb` (LevelDB `.ldb` / `.log` dosyaları).
- `LevelDb.cs`: saf C# LevelDB tablo/log okuyucu + Snappy açıcı.
- `V8Deser.cs`: Blink SerializedScriptValue (v21) + V8 ValueSerializer (v15) çözücü.
- `TeamsStore.cs`: kayıtları sohbet/mesaj/kullanıcı modeline dönüştürür (değişen dosyalar artımlı okunur).
- `HttpServer.cs`: TcpListener üzerinde küçük HTTP sunucusu + JSON API + gömülü web arayüzü (`web/index.html`).
- `Program.cs`: WinForms penceresi (adres, token, durum).

### HTTP API

Tüm uçlar `t=<token>` parametresi ister.

| Uç | Açıklama |
| --- | --- |
| `GET /api/ping` | `{"ok":true,"app":"TeamToPhone","version":"1.0.2"}` (token gerekmez) |
| `GET /api/state?t=...` | Kullanıcı adı, toplam mesaj ve sohbet listesi (başlık, son mesaj, saat, adet, üye sayısı) |
| `GET /api/messages?t=...&chat=<id>&limit=60&before=<anahtar>` | Bir sohbetin son mesajları; `before` verilirse ondan önceki sayfa |
| `GET /?t=...` | Mobil web arayüzü |

## Derleme

Depo kökünde iki klasör beklenir (depoya dahil edilmez, ~200 MB):

- `..\tools\bt\android-14` → Android build-tools 34 (`aapt2.exe`, `d8.bat`, `zipalign.exe`, `apksigner.bat`)
- `..\tools\plat\android-35` → Android platform 35 (`android.jar`)
- Python 3 (sadece APK paketleme adımı için, `android\pack_apk.py`)

```bat
build-desktop.bat   :: .NET Framework csc.exe ile dist\TeamToPhone.exe
build-apk.bat       :: aapt2 + javac + d8 + zipalign + apksigner -> dist\TeamToPhone.apk
```

> Not: APK'nın güvenilir derlemesi GitHub Actions ile yapılır (`.github/workflows/teamtophone-android.yml`, Java 17); `main`'e android ile ilgili bir değişiklik gittiğinde APK derlenir ve `v<versionName>` sürümüne eklenir. Yerel `build-apk.bat` JDK 17/21 ile çalışır (JDK 25 ile d8 iç hatası verebilir). Masaüstü EXE'si `.github` iş akışına dahil değildir, `dist\TeamToPhone.exe` olarak derlenip sürüme elle eklenir.

İmzalama anahtarı: `android\keystore\teamtophone.jks` (alias `teamtophone`, parola `teamtophone`).

## Sınırlamalar

- Yalnızca bu bilgisayardaki Teams önbelleğinde bulunan sohbetler görünür (Teams'in senkronize ettiği son mesajlar). Teams kapalıysa önbellekteki son hâli gösterilir.
- Teams resimleri kimlik doğrulaması isteyebilir; uygulama içinde görünmezse bağlantı olarak açılır.
- Mesaj gönderme, silme, arama yapma yoktur (salt okunur).
- Token, yerel ağda yetkisiz erişime karşı koruma içindir; güvendiğiniz ağlarda kullanın.

## Sürüm Notları

- **v1.0.2** — Masaüstü ajanı: gelen istekler `%LOCALAPPDATA%\TeamToPhone\access.log` dosyasına yazılır (telefon bağlantısı teşhisi için); Teams önbelleği değişmediğinde gereksiz yeniden derleme yapılmaz (bellek kullanımı düşer); `add-firewall-rule.bat` eklendi. Android uygulaması işlevsel olarak değişmedi (sürüm 1.0.2). APK, GitHub Actions ile derlenip sürüme eklenir.
- **v1.0.1** — Android sürüm artışı; `build-apk.bat` tüm derlenen sınıfları D8'e verir; GitHub Actions APK derleme/yayın iş akışı eklendi.
- **v1.0.0** — İlk sürüm: masaüstü ajanı (WinForms + HTTP API + web arayüzü), Android WebView uygulaması, Teams IndexedDB okuyucu.
