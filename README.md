# Programlama Laboratuvarı Sınav Platformu

Programlama Laboratuvarı dersi için yerel ağda çalışan bir masaüstü sınav ve kod değerlendirme uygulaması. Eğitmen bilgisayarı sunucu olarak çalışır, öğrenciler aynı ağdan bağlanır. İnternet bağlantısı gerekmez.

Sistemde çoktan seçmeli, klasik ve C kodlama soruları sorulabilir. Öğrencinin yazdığı C kodu gcc ile derlenir, test senaryolarıyla çalıştırılır ve kodun zaman ve bellek karmaşıklığı ölçülerek puana katılır.

Kullanılan teknolojiler: C#, .NET 10, Avalonia UI, ASP.NET Core, SignalR, PostgreSQL (EF Core), xUnit.

## Projeler

| Proje | Görevi |
| --- | --- |
| `src/ProgLab.Shared` | Sunucu ve uygulamaların ortak kullandığı veri tipleri |
| `src/ProgLab.Server` | ASP.NET Core sunucusu (API, veritabanı, puanlama) |
| `src/ProgLab.Client.Core` | İki masaüstü uygulamasının ortak sunucu iletişimi |
| `src/ProgLab.InstructorApp` | Eğitmen uygulaması |
| `src/ProgLab.StudentApp` | Öğrenci uygulaması |
| `src/ProgLab.Runner` | C kodunu derleyip test eden ve karmaşıklığını ölçen kısım |
| `tests/ProgLab.Server.Tests` | Sunucu testleri |
| `tests/ProgLab.Runner.Tests` | Derleme ve çalıştırma testleri (gcc gerekir, yoksa atlanır) |
| `tests/ProgLab.LoadTest` | 60 sanal öğrenciyle yük testi |

## Kurulum

### 1. Programları hazırlama

.NET 10 SDK kurulu bir bilgisayarda bir kez çalıştırılır:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\publish.ps1
```

Çıktı `artifacts\win-x64` klasörüne yazılır: `Server`, `InstructorApp` ve `StudentApp`. Bu programları çalıştıracak bilgisayarlara .NET kurmak gerekmez.

### 2. Eğitmen bilgisayarı

1. PostgreSQL 16 veya üzerini kurun ve servisin çalıştığından emin olun.
2. `Server` ve `InstructorApp` klasörlerini bilgisayara kopyalayın.
3. Veritabanını hazırlayın. Betik `postgres` parolasını sorar, uygulama parolalarını üretir ve `Server\appsettings.Local.json` dosyasına yazar:

   ```bash
   powershell -NoProfile -ExecutionPolicy Bypass -File Server\scripts\setup-local-db.ps1
   ```

4. Yönetici olarak açılmış PowerShell'de güvenlik duvarı izinlerini ekleyin (TCP 5000, UDP 47777):

   ```bash
   powershell -NoProfile -ExecutionPolicy Bypass -File Server\scripts\firewall-windows.ps1
   ```

5. Kod soruları için gcc kurun. Örneğin [MSYS2](https://www.msys2.org/) kurup MSYS2 UCRT64 penceresinde `pacman -S mingw-w64-ucrt-x86_64-gcc` komutunu çalıştırabilirsiniz. gcc `PATH`'te değilse yolunu `Server\appsettings.Local.json` dosyasına yazın:

   ```json
   "Runner": { "GccPath": "C:\\msys64\\ucrt64\\bin\\gcc.exe" }
   ```

   Sunucu açılırken kullandığı derleyiciyi loga yazar. gcc yoksa çoktan seçmeli ve klasik sorular yine çalışır, yalnızca kod soruları derlenemez.
6. `Server\ProgLab.Server.exe` dosyasını kendi klasöründen çalıştırın. İlk açılışta tablolar ve örnek veriler oluşturulur. İlk açılışta logda `__EFMigrationsHistory` ile ilgili bir `[ERR]` satırı görülebilir; tablo henüz oluşmadığı için normaldir.
7. `InstructorApp\ProgLab.InstructorApp.exe` ile `egitmen` kullanıcısıyla giriş yapın. İlk parola `appsettings.Local.json` içindeki `Seed:InstructorTemporaryPassword` değeridir ve ilk girişte değiştirilir. Ana sayfada sunucunun adresi yazar.

### 3. Öğrenci bilgisayarları

Yalnızca `StudentApp` klasörünü kopyalayıp `ProgLab.StudentApp.exe` dosyasını çalıştırın. Uygulama sunucuyu ağda kendisi bulur; bulamazsa eğitmen ana sayfasındaki adres elle yazılır.

Örnek öğrenciler **İlk kez giriyorum** seçeneğiyle girer: numara `2026900001`–`2026900030`, e-posta `<numara>@ogr.demo.local`.

### Bağlantı sorunları

- **Sunucu listede görünmüyor:** Adresi elle yazın. Ağ UDP yayınını engelliyor olabilir.
- **Elle yazılan adres de bağlanmıyor:** Sunucu bilgisayarında `firewall-windows.ps1` betiğinin çalıştırıldığını kontrol edin.
- **Güvenlik duvarı doğru ama yine bağlanmıyor:** Okul veya kütüphane ağları cihazların birbirine bağlanmasını engelleyebilir. Kendi modeminizi veya telefon erişim noktasını kullanın.
- **"Sertifika değişti" uyarısı:** Sunucu yeniden kurulduysa öğrenci bilgisayarında `%AppData%\ProgLab\StudentApp\client.json` dosyasını silin.
- **Sunucu açılmıyor:** PostgreSQL servisinin çalıştığını ve `appsettings.Local.json` dosyasının olduğunu kontrol edin. Hata ayrıntısı `Server\logs` klasöründedir.

## Geliştirme ortamında çalıştırma

.NET 10 SDK gerekir. Önce "Veritabanı" bölümündeki betiği çalıştırın. Sonra Visual Studio'da `ProgLab.sln` dosyasını açın veya terminalden:

```bash
dotnet build
dotnet test
dotnet run --project src/ProgLab.Server
```

Sunucu açıkken uygulamalar ayrı terminallerden açılır:

```bash
dotnet run --project src/ProgLab.InstructorApp
dotnet run --project src/ProgLab.StudentApp
```

Sunucu `https://0.0.0.0:5000` adresini dinler, sağlık kontrolü `https://localhost:5000/api/health` adresindedir. Sertifika ilk açılışta `src/ProgLab.Server/certs/server.pfx` olarak üretilir.

Testler gcc'yi önce `PROGLAB_GCC` ortam değişkeninde, sonra `PATH`'te, sonra `C:\msys64\ucrt64\bin`, `C:\msys64\mingw64\bin` ve `C:\MinGW\bin` klasörlerinde arar. Testler `proglab_test` veritabanında geçici şemalar kullanır, asıl veritabanına dokunmaz.

Yük testi 60 sanal öğrenciyle sınava katılma, cevap kaydetme, kod çalıştırma ve teslimi ölçer. Geçici bir sunucu ve şema kullanır. Çalışan sunucuyu kapattıktan sonra:

```bash
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\load-test.ps1
```

## Güvenlik

- Öğrenci uygulaması sunucu sertifikasının parmak izini ilk bağlantıda kaydeder, sonra yalnızca ona güvenir.
- Veritabanı parolası gibi gizli bilgiler `src/ProgLab.Server/appsettings.Local.json` dosyasında durur ve Git'e eklenmez. Örnek biçim `appsettings.Local.example.json` dosyasındadır.

## Veritabanı

`scripts\setup-local-db.ps1` betiği sınırlı yetkili `proglab_app` kullanıcısını ve `proglab`, `proglab_test` veritabanlarını oluşturur. Hiçbir şeyi silmez. Sunucu her açılışta migration'ları uygular.

Yeni migration eklemek için:

```bash
dotnet ef migrations add MigrationAdi --project src/ProgLab.Server --output-dir Data/Migrations
```
