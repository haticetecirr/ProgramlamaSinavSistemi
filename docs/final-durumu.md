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

## F3 — Kod sorusu ve test case (2026-12-10)

**Karar (Bölüm 22, K2 — test case ağırlıkları):** Tasarımdaki öneri uygulandı: eğitmen her test case'e ağırlık verir, varsayılan 1. Ağırlıkların puana nasıl yansıyacağı F6'da (`CodingGrader`) kullanılacak.

**Sunucu:**

- Kod sorusu artık kaydedilebiliyor. Vizede reddediliyordu (`UNSUPPORTED_QUESTION_TYPE`).
- Kod ayarları ve test case'ler soruyla birlikte tek istekte kaydedilir (`SaveQuestionRequest.Coding`, `TestCases`). Böylece vizenin sürümleme kuralı aynen geçerlidir: kilitli kod sorusu düzenlenince yeni sürüm oluşur ve eski sürümün test case'leri değişmez (FT-05).
- Kurallar (`CodingQuestionRules`):
  - Girdi şablonu beş şablondan biri olmalıdır ve tek biçimde saklanır.
  - Süre 100 ms–10 sn, bellek 16 MB–1 GB aralığında olmalıdır.
  - Ağırlıklar ya üçü birden boştur ya da toplamları 100'dür.
  - Soruda 1–50 test case olabilir.
  - Beklenen çıktı boş olamaz; girdi ve çıktı en fazla 1 MB'tır.
  - Test ağırlığı 0'dan büyük olmalıdır.
- Tasarım 15.2'deki uç noktalar:
  - `PUT /api/questions/{id}/coding-spec`
  - `GET, POST /api/questions/{id}/test-cases`
  - `PUT, DELETE /api/test-cases/{id}`
  - Bu uç noktalar yalnızca kilitli olmayan soruda çalışır. Kilitli soruda 409 `QUESTION_LOCKED` döner ve eğitmen soruyu düzenleyip kaydeder (yeni sürüm oluşur). Son test case silinemez.
- Örnek çözümle doğrulama (FT-06):
  - `POST /api/questions/validate-coding` formdaki kaydedilmemiş hâli sınar; `POST /api/questions/{id}/validate` kayıtlı soruyu sınar.
  - Örnek çözüm öğrenci koduyla aynı yoldan geçer: tarama, gcc ve sandbox. Hiçbir şey veritabanına yazılmaz.
  - gcc yoksa 503 `COMPILER_UNAVAILABLE` döner.
- Runner sunucuya bağlandı: `appsettings.json` içindeki `Runner` bölümü (gcc yolu, çalışma klasörü `runs/`). `runs/` Git dışındadır.
- **Geçici kural:** Kod sorulu sınav henüz yayınlanamaz (422 `CODING_NOT_YET_SUPPORTED_IN_EXAMS`). Öğrenci uygulaması bu soruyu F4'e kadar gösteremez. F4 bu kontrolü kaldıracak.

**Eğitmen uygulaması:**

- Soru formuna "Kod (C)" tipi eklendi. Bu tip seçilince `CodingQuestionEditorView` açılır. Formda şunlar var:
  - başlangıç kodu
  - beklenen zaman ve bellek karmaşıklığı
  - girdi şablonu ve değer aralığı
  - süre ve bellek sınırı
  - varsayılan ya da soruya özel puan ağırlıkları
  - test case listesi (girdi, beklenen çıktı, gizli, ağırlık)
  - örnek çözüm kutusu ve "Doğrula" düğmesi
- Doğrulamada her test case'in altında OK ya da hatanın türü ile örnek çözümün çıktısı görünür. Derleme hataları satır ve sütunuyla listelenir.
- Soru bankası listesi, tip filtresi ve sınav editörü "Kod" tipini gösterir.

**Güvenlik:** Derleme sırasında yeni bir uyarı çıktı. JWT kütüphanesinin getirdiği `Microsoft.Bcl.Cryptography 10.0.2` sürümünde yüksek önemde bir açık var (GHSA-jhxf-6qff-p2jg). Düzeltilmiş 10.0.16 sürümü sunucu projesine sabitlendi. Tüm çözümde açıklı paket kalmadı.

**Doğrulama:** 0 hata, 0 uyarı. 624/624 test geçti (sunucu 549, Runner 75).

- FT-05: 5 test case'li kod sorusu kaydedildi. Kilitlenince düzenleme yeni sürüm oluşturdu ve eski sürümün 5 test case'i aynı kimliklerle kaldı.
- FT-06: 3. testin beklenen çıktısı yanlış yazıldı (6 yerine 9). Doğrulama yalnızca o testi WA olarak gösterdi; düzeltince "Doğrulandı" sonucu geldi. Bu senaryo hem API'de hem eğitmen formunun ViewModel'inde denendi.
- Ayrıca denendi:
  - 10 farklı hatalı istek 422 döndü ve hiçbiri kaydedilmedi.
  - Kilitli soruda tek tek uç noktalar 409 döndü.
  - Kod sorusundan klasiğe geçişte ayarlar ve testler silindi.
  - Öğrenci bu uç noktalara erişemedi.
  - Derleme hatası satırıyla gösterildi.
  - Yasaklı çağrı derlenmeden reddedildi.
- Vizedeki "kod sorusu reddedilir" testi "ayarsız kod sorusu reddedilir" olarak güncellendi.

**Açık kalanlar:**

- **Ekran göz ile denetlenmedi.** `CodingQuestionEditorView` derleniyor ve arkasındaki ViewModel akışları testli. Ancak uygulama açılıp ekranın görünümüne bakılmadı.
- **Karmaşıklık kontrolü F5'te gelecek.** Doğrulama beklenen karmaşıklıkla uyumu henüz kontrol etmiyor; ekranda bu not gösteriliyor.
- **Linux/macOS hâlâ denenmedi** (F2'deki not geçerli).

## F4 — Öğrenci kod editörü ve deneme (2026-12-10)

**Kararlar (Bölüm 22):**

- **K7 — deneme hakkı:** Eğitmen sınav formunda soru başına deneme hakkı girer; boş bırakırsa sınırsızdır (`exams.max_code_runs`, 1–100). Yalnızca derlenen denemeler haktan düşer. Derleme hatası veren veya yasaklı çağrı nedeniyle reddedilen deneme sayılmaz. Hak dolunca kod kaydedilmeye devam eder ve teslimde değerlendirilir.
- **K8 — gizli testler:** Öğrenci gizli testlerin yalnızca sayısını görür. Girdisi, beklenen çıktısı ve sonucu öğrenciye giden hiçbir yanıtta yer almaz. Deneme gizli testleri hiç çalıştırmaz.

**Sunucu:**

- Kod cevabı otomatik kayıtla `answers.code_text` kolonuna yazılır (vize kayıt kuyruğu, en fazla 64 KB). Kod değişince eski puan silinir.
- Sınav kâğıdında kod sorusu için başlangıç kodu, süre ve bellek sınırı, açık testler, gizli test sayısı, deneme hakkı ve son deneme gelir.
- Tasarım 15.2'deki uç noktalar:
  - `POST /api/student/submissions/{sid}/answers/{eqId}/runs`: deneme. Kod kaydedilir, hak kontrol edilir, kuyruğa alınır; `202` ile çalıştırma numarası ve kuyruk sırası döner.
  - `GET /api/student/code-runs/{id}`: öğrencinin kendi sonucu (yalnızca açık testler). Başkasının sonucu 403 döner.
  - `GET /api/code-runs/{id}`: eğitmen için tam sonuç (kod, gizli testler, ağırlıklar).
- Hata kodları: hak dolunca 409 `RUN_LIMIT`; önceki deneme bitmeden yenisi istenirse 409 `RUN_IN_PROGRESS`. Böylece bir öğrenci kuyruğu dolduramaz.
- `CodeRunQueue` ve `CodeRunWorker` (arka plan servisi): istek önce veritabanına `Queued` olarak yazılır, sonra kuyruğa girer. En fazla `çekirdek − 2` iş aynı anda çalışır. Sunucu iş ortasında kapanırsa yarım kalan işler açılışta yeniden işlenir.
- Bir çalıştırmanın adımları: tarama (yasaklı çağrı satır numarasıyla gösterilir) → gcc → testler → sonuç. `CodeRunFinished` bildirimi yalnızca o öğrencinin bağlantılarına gider. Bildirim kaçarsa istemci saniyede bir sorar.
- **Resmi değerlendirme (FT-10):** Öğrenci teslim ettiğinde de süre dolduğunda ya da eğitmen sınavı bitirdiğinde de kayıtlı son kod `Official` çalıştırma olarak yazılır ve tüm testlerde (gizliler dahil) çalışır. Bitince gönderim yeniden puanlanır. Çalıştırmanın "bitti" olarak işaretlenmesi ve puanın yazılması aynı veritabanı işleminde yapılır.
- **Ara puanlama (`CodingGrader`):** puan × (geçen testlerin ağırlık toplamı / tüm ağırlıklar). Derlenmeyen, reddedilen veya henüz bitmeyen çalıştırma 0 puandır; bitince puan güncellenir. Karmaşıklık payları (varsayılan %15 + %15) F5–F6'da eklenecek; o zamana kadar puanın tamamı testlerden gelir.
- F3'teki geçici "kod sorulu sınav yayınlanamaz" kuralı kaldırıldı.

**Öğrenci uygulaması (`CodeQuestionView`):**

- AvaloniaEdit 12.0.0 (MIT, AvaloniaUI) editörü eklendi. Sağladıkları:
  - C renklendirme, satır numarası, otomatik girinti
  - derleme hatası olan satırda kırmızı, uyarıda sarı zemin
- "Çalıştır" düğmesi, kalan deneme hakkı, kuyruk sırası, derleme mesajları (satır ve sütun) ve açık testlerin sonucu. Geçmeyen testte girdi, beklenen çıktı ve öğrencinin çıktısı yan yana gösterilir.
- Açık testler çalıştırmadan önce de görünür. Gizli testlerin yalnızca sayısı yazar.
- Ekran yeniden açılınca kod ve son denemenin sonucu geri gelir. Sınav kapanınca editör salt okunur olur.
- Başlangıç kodu tek başına "cevaplandı" sayılmaz.

**Eğitmen uygulaması:** Sınav formuna "Kod sorusu deneme hakkı" alanı eklendi.

**Doğrulama:** 0 hata, 0 uyarı. 632/632 test geçti (sunucu 557, Runner 75). Açıklı paket yok.

- FT-07: Doğru çözümde iki açık test OK geldi. Deneme gizli testi çalıştırmadı. Kâğıdın ve sonucun ham JSON yanıtında gizli testin girdisi (7777) ve çıktısı hiç geçmedi.
- FT-08: Yanlış çıktıda sonuç WA oldu; girdi 3, beklenen 9, öğrencinin çıktısı 10 gösterildi.
- FT-09: Hak 2 iken derleme hatalı ve yasaklı çağrılı denemeler haktan düşmedi. İki derlenen denemeden sonra üçüncüsü 409 `RUN_LIMIT` döndü. Kod kaydı devam etti.
- FT-10: Eğitmen sınavı bitirdi ve sonuçlar şöyle oldu:

  | Öğrencinin durumu | Puan |
  |---|---|
  | Hiç çalıştırmadan doğru kod kaydetti | 10/10 |
  | Gizli testi (ağırlık 2) geçemeyen kod kaydetti | 5/10 |
  | Kod yazmadı | 0 (çalıştırma oluşmadı) |
  | Kendisi teslim etti | 10/10 |

  Resmi çalıştırma gizli dahil 3 testi koştu ve eğitmen gizli test sonucunu gördü.
- Ayrıca denendi:
  - başka öğrencinin sonucu 403 döndü
  - sınav bittikten sonra deneme 409 döndü
  - deneme hakkı 0 girilince 422 döndü
  - öğrenci ekranının ViewModel'i gerçek API ile çalıştı: derleme hatası işareti, WA ayrıntısı, OK sonucu, hak bitince düğmenin kapanması, ekran yeniden açılınca son sonucun gelmesi

**Gözlem:** Laboratuvardaki 32-bit MinGW, `%lld` için `-Wall` uyarısı veriyor ama program doğru çalışıyor. Öğrenci bunu sarı uyarı olarak görür. Windows'ta program çıktısı `\r\n` ile biter; karşılaştırma bunu zaten yok sayıyor, ekranda da `\n`'e çevrilerek gösterilir.

**Açık kalanlar:**

- **Ekranlar göz ile denetlenmedi.** `CodeQuestionView` (AvaloniaEdit) ve sınav formundaki yeni alan derleniyor ve ViewModel'ler testli. Ancak uygulama açılıp editörün görünümüne bakılmadı. F3'teki eğitmen ekranı için de aynı not geçerli.
- **Puan şimdilik yalnızca testlerden geliyor.** Karmaşıklık ölçümü F5'te, nihai puanlama F6'da gelecek.
- **Dışarıdan yapıştırma engeli** (tasarımda isteğe bağlı) yapılmadı.
- **Linux/macOS hâlâ denenmedi.**
