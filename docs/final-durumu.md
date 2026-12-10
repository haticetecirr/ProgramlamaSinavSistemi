# Final Durumu

Vize `v1.0-vize` etiketindedir. Final, `final` dalında aşama aşama ilerler. Her aşama vizeyi bozmadan yalnızca ekleme yapar.

## F1 — Final veritabanı (2026-12-10)

**Yapılanlar** (Tasarım Bölüm 14):

- `ProgLab.Shared/Enums`: `ComplexityClass`, `RunKind`, `RunStatus`, `TestStatus`, `ComplexityStatus`, `DiagnosticSeverity`. Hepsi smallint olarak saklanır.
- 8 yeni tablo: `coding_specs`, `test_cases`, `benchmark_inputs`, `code_runs`, `compile_diagnostics`, `test_results`, `complexity_measurements`, `complexity_results`. Yapılandırmaları `Data/Configurations/CodingConfigurations.cs` dosyasındadır.
- Mevcut tablolara 2 boş bırakılabilir kolon eklendi: `answers.code_text` ve `exams.max_code_runs`. Vize kolonlarından hiçbiri silinmedi ve tipi değişmedi.
- Kontroller:
  - `ck_coding_specs_weights`: üç ağırlık ya hep boştur ya da hepsi doludur ve toplamları 100'dür.
  - `ck_coding_specs_limits`: süre ve bellek sınırları pozitif olmalıdır.
  - `ck_test_cases_weight`: test ağırlığı pozitif olmalıdır.
  - `ck_exams_max_code_runs`: deneme hakkı boştur ya da 1 ve üzeridir.
- Kilitli soru koruması genişletildi: yayınlanmış bir sınavdaki kod sorusunun test case'leri ve kod ayarları da değiştirilemez.
- Migration'lar:
  - `AddCodingSupport` yalnızca ekleme yapar.
  - `AddReportViews` rapor view'larını SQL ile oluşturur:
    - `v_submission_summary`: öğrenci bazında doğru sayısı, puan, geçen test oranı, ortalama süre, tepe bellek ve karmaşıklık uyumu.
    - `v_exam_class_stats`: sınav bazında katılım, ortalama, medyan, en yüksek ve en düşük puan, soru başarı oranları ve karmaşıklık uyum oranları.
  - Karmaşıklık uyumunda "belirlenemedi" durumu için eğitmen kararı ölçümün yerine geçer.

**Doğrulama:**

1. Gerçek `proglab` veritabanının yedeği `pg_dump` ile alındı: `backups/proglab-vize-20261210-1135.dump`. Klasör Git dışındadır.
2. Yedek, `proglab_test` içinde ayrı bir şemaya (`f1copy`) yüklendi. İki migration bu vize verisi dolu kopyaya uygulandı. 17 cevap, 10 gönderim ve puan toplamı (104,50) değişmedi; yeni `code_text` kolonu tüm eski cevaplarda boş kaldı.
3. Migration geri alındı (`RequireExamDuration`'a dönüş; tablo sayısı 13'e indi) ve yeniden uygulandı (23).
4. View'lar örnek kod çalıştırma verisiyle elle denendi; değişiklikler geri alındı. Ağırlıklı geçen oran 1/4 = 0,25 çıktı ve eğitmen kararı ölçümü geçersiz kıldı.
5. `dotnet test`: 515/515 geçti. Bunların 474'ü vize testidir; 41 test yeni şema ve kurallar içindir.

**Test sırasında bulunan hata:** Ağırlık kontrolü, ağırlıklardan biri boş olduğunda satırı geçiriyordu (NULL karşılaştırması). `IS NOT NULL` eklenerek düzeltildi ve test ile korunuyor.

**Bilerek yapılmayanlar:**

- Gerçek `proglab` veritabanına migration uygulanmadı. Sunucu bu daldan ilk kez başlatıldığında migration'ları kendisi uygular. Yedek hazırdır.
- Runner, değerlendirme ve ekranlar sonraki aşamaların işidir.

## F2 — Runner çekirdeği (2026-12-10)

**Yapılanlar** (Tasarım Bölüm 15): Yeni `ProgLab.Runner` sınıf kütüphanesi. Veritabanını bilmez, yalnızca Shared'a bağlıdır.

- `Compilation/SourceScanner`: Yorumlar ve dizgeler ayıklandıktan sonra yasaklı kullanımları satır numarasıyla bulur:
  - komut ve süreç çağrıları: `system`, `popen`, `fork`, `exec*`, `CreateProcess`
  - ağ çağrıları: `socket`
  - dosya sistemini değiştiren çağrılar: `remove`, `rename`
  - yazma kipinde `fopen`
  - yasaklı başlıklar: `windows.h`, `winsock2.h`, `sys/socket.h`
- `Compilation/GccCompiler`: Sabit bayraklarla derler (`gcc -std=c11 -O2 -Wall main.c -o prog -lm`). gcc de sandbox içinde çalışır: 10 sn ve 1 GB sınırı.
- `Compilation/DiagnosticParser`: gcc çıktısından satır, sütun, hata/uyarı ve mesajı çıkarır. Bağlayıcı hataları satırsız gelir. Çalışma klasörünün tam yolu öğrenciye gösterilmez.
- `Execution/WindowsJobSandbox` (Windows Job Object):
  - Süreç askıda başlatılır, job'a alınır, sonra devam ettirilir.
  - Uygulanan sınırlar: bellek, CPU süresi, tek süreç (alt süreç açılamaz) ve duvar saati.
  - Job kapanınca her şey ölür; çökme penceresi açılmaz.
  - Çocuk sürece yalnızca 3 boru ucu geçer.
  - Sunucunun ortam değişkenleri (bağlantı dizesi gibi) programa geçmez.
- `Execution/PosixRlimitSandbox` (Linux/macOS):
  - `ulimit` ile bellek, CPU, süreç ve dosya boyutu sınırları uygulanır.
  - Bellek 10 ms'de bir izlenir ve sınırı aşan süreç sonlandırılır.
  - Ortam değişkenleri temizlenir.
- `Testing/TestCaseRunner` + `OutputComparer`:
  - Sonuçlar OK/WA/TLE/MLE/RE olarak sınıflanır.
  - Karşılaştırma boşluk toleranslıdır.
  - stdout 1 MB ile sınırlıdır; aşılırsa sonuç RE olur.
- `Sandbox/WorkDirectory`: Her çalıştırma için geçici bir klasör açılır ve iş bitince silinir.
- `Sandbox/ConcurrencyGate`: En fazla max(1, çekirdek − 2) iş paralel çalışır. Ölçümler tek tek çalışır ve başka hiçbir işle aynı anda çalışmaz.

**Doğrulama (Windows 11, MinGW gcc 6.3.0):** `ProgLab.Runner.Tests` 75/75 geçti ve üç kez üst üste çalıştırıldı.

| Test | Sonuç |
| --- | --- |
| FT-01 `system()` | Derlenmeden reddedildi, satır numarası gösterildi |
| FT-02 sözdizimi hatası | Satır 3, sütun 13 doğru bulundu |
| FT-03 sonsuz döngü | TLE; süreç öldü (çalışma klasörü silinebildi) |
| FT-04 1 GB bellek | MLE |
| Ek denemeler | 64 MB kullanım doğru ölçüldü. Sıfıra bölme, NULL yazma, `exit(3)` ve yığın taşması RE oldu, takılma olmadı. Çıktı seli RE oldu. Tarama atlansa bile `system()` alt süreç açamadı. Sunucunun gizli ortam değişkeni programa görünmedi. 300 bin sayılık girdi kilitlenmeden işlendi. 8 paralel çalıştırma birbirini etkilemedi. |

Tüm çözüm: 0 hata, 0 uyarı. 591/591 test geçti (vize ve F1 dahil 516, Runner 75).

**Açık kalanlar:**

- **Linux ve macOS denenmedi.** Bu bilgisayarda gerçek Linux/macOS yok. WSL'de gcc var ama .NET kurulu değil. `PosixRlimitSandbox` yazıldı ve derleniyor, fakat çalışırken görülmedi. F2'nin "üç platformda çalışır" ölçütü bu yüzden şimdilik yalnızca Windows için karşılandı.
- **gcc sürümü:** Bu bilgisayardaki gcc eski MinGW.org 6.3.0 (32 bit). Tasarım MinGW-w64 öneriyor. Kurulum belgesine eklenmeli; yol `RunnerOptions.GccPath` ile ayarlanır.
- **Sunucuya bağlama F4'te yapılacak:** Runner henüz sunucuya bağlanmadı. `CodeRunQueue`, `CodeEvaluationService` ve `appsettings.json` içindeki `Runner` bölümü F4'ün işidir.
