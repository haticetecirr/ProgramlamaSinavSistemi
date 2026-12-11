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

## F5 — Karmaşıklık ölçümü (2026-12-10)

Program giderek büyüyen girdilerle (n = 16, 32, 64 …) çalıştırılır. Sürenin ve belleğin nasıl büyüdüğüne bakılarak O(1), O(log n), O(n), O(n log n), O(n²), O(n³) veya O(2ⁿ) tahmin edilir. Sonuç kesin Big-O değil, ölçüme dayalı bir tahmindir; her gösterildiği yerde "Karmaşıklık ölçüme dayalı tahmindir." notu yazar.

**Runner (`src/ProgLab.Runner/Complexity`):**

- `InputGenerator`: sorudaki şablona göre girdi üretir. Aynı n her zaman aynı tohumla aynı girdiyi verir.
- `BenchmarkRunner`: n'i ikişer katlayarak ölçer. Şu durumlarda durur: 5 sn bütçe dolar, bir çalışma süre sınırını aşar ya da hata verir, n 2²⁴'e ulaşır, girdi 16 MB'ı aşar.
- `ComplexityEstimator`: zaman ve bellek için ayrı tahmin yapar.

**Kalibrasyon:** Tasarımdaki yöntem ilk denemede örnek programları doğru sınıflayamadı. Gerçek C programlarıyla (doğrusal arama, kabarcık sıralaması, birleştirme sıralaması, formülle hesap, gürültülü program) ölçüm yapılarak şunlar değiştirildi:

| Değişiklik | Neden |
|---|---|
| Ölçüm programı yalnızca işlemcinin hızlı (performans) çekirdeklerinde çalışır | Laboratuvar bilgisayarı (i7-13650HX) karma çekirdekli; aynı program yavaş çekirdeğe düşünce ~2 kat uzun sürüyordu |
| Süre olarak işlemci döngü sayacı kullanılır (duvar saati değil) | Bilgisayardaki başka işler ve bekleme süreyi şişiriyordu |
| Girdi programa boru yerine dosyadan verilir; boru tamponu 1 MB'a çıkarıldı | Borudan aktarım süresi her seferinde farklıydı |
| Her n için tekrarların **medyanı yerine en küçüğü** alınır (bellek için medyan kalır) | Gürültü süreyi yalnızca uzatır; en kısa süre gerçeğe en yakın olandır |
| Hızlı çalışmalarda (< 60 ms) 5 tekrar, çok yavaşlarda (≥ 400 ms) tek tekrar; ilk n'den önce 2 ısınma çalışması | Az tekrar gürültülü, çok tekrar bütçeyi bitiriyordu |
| Model yalnızca "büyüme bölgesine" (süre başlangıç süresinin 2 katını geçtikten sonra) uydurulur | Küçük n'lerde süre yalnızca programın açılma süresidir, şekil hakkında bilgi taşımaz |
| Büyüme derecesi (n, n², n³) en büyük 5 noktanın log-log eğiminden okunur (Theil–Sen: tek bir sapan ölçüm sonucu bozamaz) | Kabarcık sıralamasında dizi önbelleğe sığmayı bırakınca süre bir adımda 9 kat artıyor ve O(n³) gibi görünüyordu |
| O(n) ile O(n log n), "n başına süre n büyüdükçe artıyor mu?" sorusuyla ayrılır (eşik: katlama başına %4) | İkisinin eğimi neredeyse aynıdır |
| R² ≥ 0,90 şartı O(n log n) ve altı için aranır; O(n²) ve üstünde R² yalnızca raporlanır | Önbellek etkisi eğrinin biçimini bozuyor ama derece eğimden net okunuyor |
| Bellek: değişim 24 KB'tan azsa O(1) (tasarımda 64 KB) | Sabit bellekli programlar en çok 1 sayfa (4 KB) oynuyordu; 16 bin elemanlı dizi (64 KB) ise O(1) sayılıyordu |
| Büyüme bölgesinde en az 3 nokta (tüm ölçümde en az 5 nokta kuralı aynen geçerli) | O(n³) program her adımda 8 kat yavaşlar; bütçeye ancak 3 adım sığar |
| n büyürken süre belirgin biçimde düşerse "Belirlenemedi" | Gürültülü programı yakalar |

**Tasarımdan küçük sapma:** `NString` şablonunda girdi yalnızca harf dizisi değil, önce `n`, sonra dizi olarak verilir. Diğer şablonlarla aynı biçimde olsun ve öğrenci uzunluğu okuyabilsin diye böyle yapıldı.

**Sunucu:**

- Deneme veya resmi çalıştırmada en az bir test geçtiyse testlerden sonra karmaşıklık ölçülür. Hiç test geçmeyen kod ölçülmez; hatalı çıktı veren programın karmaşıklığı anlamlı değildir.
- Ölçüm `ConcurrencyGate` ile tek başına yapılır. Bu sırada başka derleme veya test çalışmaz, böylece süreler bozulmaz. Bunun bir bedeli var: bir çalıştırma ölçümle birlikte birkaç saniye (en çok ~5 sn + ısınma) daha uzun sürer ve kuyruk buna göre yavaşlar.
- Ölçüm girdileri soru başına bir kez üretilip `benchmark_inputs` tablosuna yazılır; aynı sorudaki herkes aynı girdilerle ölçülür. Ham ölçümler `complexity_measurements`'a (bellek taban çıkarılmış olarak), sonuç `complexity_results`'a yazılır.
- Uyum: ölçülen sınıf beklenenle aynı veya daha iyiyse `time_matches`/`space_matches` = evet. Beklenenden kötüyse hayır. "Belirlenemedi" ise boş kalır; karar F6'da eğitmene bırakılacak.
- Aynı soruda aynı kod (aynı SHA-256 özeti) daha önce ölçüldüyse yeniden ölçülmez, sonuç kopyalanır. Öğrencinin son denemesi ile teslimdeki resmi çalıştırma çoğu zaman aynı kod olduğu için teslimde ölçüm beklenmez.
- Öğrenciye yalnızca tahmin edilen sınıflar gider. Beklenen karmaşıklık ve uyum bilgisi gitmez, ipucu olmasın diye.
- Eğitmen için `GET /api/code-runs/{id}`: tahmin, R², beklenenle uyum ve ham ölçümler. Grafikler raporlama aşamasında gelecek.
- "Doğrula" (eğitmen): örnek çözüm en az bir testi geçerse ölçülür ve beklenen karmaşıklıkla karşılaştırılır. Sonuçta gerekçe ("Program çok hızlı…" gibi) ve ölçümün neden durduğu da gösterilir.
- **Puanlama değişmedi:** puanın tamamı hâlâ testlerden gelir. Karmaşıklık payları ve "Belirlenemedi" kararı F6'da gelecek.

**Ekranlar:**

- Öğrenci editöründe testlerin altında "Tahmini karmaşıklık — zaman: O(n), bellek: O(1)" satırı ve not çıkar. Ölçülmediyse nedeni yazar.
- Eğitmenin soru formunda "Doğrula" sonucuna "Zaman: O(n) ✓ beklenen O(n) ile uyumlu (R² 0,99)" biçiminde satırlar eklendi.

**Doğrulama:** 0 hata, 0 uyarı. 665 test geçti (sunucu 561, Runner 104); 1 test elle çalıştırılan kalibrasyon testidir ve atlandı. Yeni paket eklenmedi.

- FT-11 (doğrusal arama): zaman O(n), bellek O(1).
- FT-12 (kabarcık sıralaması): zaman O(n²).
- FT-13 (birleştirme sıralaması): bellek O(n). Zaman denemelerin bir kısmında O(n log n), bir kısmında O(n) çıktı (aşağıya bakın). Test, tasarımdaki eşleşme kuralını doğrular: sonuç beklenen O(n log n)'den kötü değil.
- FT-14 (gürültülü program): "Belirlenemedi".
- Formülle hesaplayan program O(1) çıktı.
- Süre ölçümü bilgisayarın o anki yüküne bağlı olduğu için bu testler beklenen sonucu görene kadar en fazla 3 kez ölçer ve her denemeyi günlüğe yazar. Ayrıca tahmin edici, gürültüsüz yapay verilerle ayrıca test edildi; O(n log n) dahil tüm sınıflar doğru çıktı.
- Sunucu testleri:
  - Ölçüm denemede yapıldı ve girdiler soruya kaydedildi.
  - Öğrencinin ham yanıtında uyum ve beklenen karmaşıklık bilgisi yoktu.
  - Aynı kod ikinci öğrencide yeniden ölçülmedi, sonuç kopyalandı.
  - Test geçmeyen kod ölçülmedi.
  - "Doğrula", O(1) beklenen soruda O(n) çözümü uyumlu saymadı.

**Açık kalanlar:**

- **O(n) ile O(n log n) ayrımı güvenilir değil.** Ölçülen aralıkta aradaki fark katlama başına yalnızca ~%5, ölçüm gürültüsü de bu kadar. Eşik, öğrenciyi haksız yere cezalandırmamak için O(n) yönünde tutuldu: son ayarla yapılan 10 doğrusal arama ölçümünün 2'si yine de O(n log n) çıktı (FT-11 testi bu yüzden yeniden ölçmek zorunda kalabiliyor). Bu yüzden F6'daki eğitmen kararı önemli.
- Ölçüm yalnızca bu bilgisayarda kalibre edildi. Laboratuvar bilgisayarlarında bir kez denenmeli; elle çalıştırılan `ComplexityCalibrationTests` bunun için duruyor.
- O(log n) ve O(2ⁿ) gerçek programla denenmedi. O(2ⁿ) bir program n = 32'de zaman sınırını aştığı için genellikle "Belirlenemedi" çıkar.
- Belirlenemedi gerekçesi yalnızca "Doğrula"da gösteriliyor; veritabanında saklanmıyor.
- **Ekranlar göz ile denetlenmedi.**
- **Linux/macOS hâlâ denenmedi.** Linux'ta işlemci süresi ve çekirdek seçimi yok, duvar saati kullanılır.

## F6 — Kod sorusu puanlama (2026-12-10)

**Kararlar:**

- **K1:** varsayılan dağılım test %70, zaman karmaşıklığı %15, bellek karmaşıklığı %15. Soru formunda "Bu soruya özel" seçilirse sorunun ağırlıkları kullanılır (toplam 100). Varsayılanlar `appsettings.json` içindeki `Runner` bölümünden (`DefaultTestWeightPct` vb.) değiştirilebilir.
- **K3:** karmaşıklık beklenen veya daha iyiyse pay tam verilir, daha kötüyse 0.

**Formül:** `puan = P × (w_test × t + w_zaman × K_z + w_bellek × K_b) / 100`

- `t` = geçen testlerin ağırlık toplamı / tüm testlerin ağırlık toplamı.
- `K` = eğitmen kararı varsa o (uyumlu 1, uyumsuz 0), yoksa ölçüm sonucu (uyumlu 1, kötü 0).
- Hiç test geçmezse karmaşıklık ölçülmez, K = 0 ve puan kesindir.
- Derlenmeyen veya yasaklı çağrı nedeniyle reddedilen kod 0 puandır.

**Geçici puan:**

- Karmaşıklık "Belirlenemedi" ise ve eğitmen karar vermediyse o pay şimdilik 0 sayılır, puan **geçici** işaretlenir (`answers.is_provisional`, yeni migration `AddProvisionalScore`).
- Ağırlığı 0 olan pay için "Belirlenemedi" puanı geçici yapmaz.
- Ölçüm hata verirse sonuç artık "Belirlenemedi" olarak yazılır; böylece eğitmen karar verebilir.
- Sonuç listesinde puanın yanında "(geçici)" yazar; gönderim ayrıntısında toplamın ve sorunun yanında da.
- Öğrenci cevabını değiştirirse geçici işareti de puanla birlikte sıfırlanır.

**Eğitmen kararı:** `PUT /api/code-runs/{id}/complexity-decision`, gövde `{ "time": true|false|null, "space": true|false|null }`.

- `null` = karar yok, ölçüm geçerli olur. Karar yalnızca "Belirlenemedi" için değil, ölçümün yanlış sınıfladığı durumlar için de verilebilir (ör. O(n) çözüm O(n log n) ölçüldüyse).
- Yalnızca cevabın **en son resmi** değerlendirmesi için verilebilir; ölçülmemiş çalıştırmada 409 `COMPLEXITY_NOT_DECIDABLE` döner.
- Gönderim aynı işlemde, satır kilidiyle yeniden puanlanır; karar `COMPLEXITY_DECIDED` olayıyla eski ve yeni puanla loglanır.
- Eğitmen uygulaması: gönderim ayrıntısında kod sorusu için geçen test ağırlığı, puan dağılımı, ölçülen/beklenen karmaşıklık ve "Ölçüme göre / Uyumlu say / Uyumsuz say" seçimleriyle "Kararı kaydet" düğmesi var.

**Doğrulama:** 0 hata, 0 uyarı. Son üç tam çalıştırmada 681 test geçti (sunucu 576, Runner 104), 1 elle çalıştırılan kalibrasyon testi atlandı. Yeni paket eklenmedi.

- Puanlayıcı birim testleri (12): varsayılan 70/15/15, FT-15 formülü (70/15/15 → 6,75; 50/25/25 → 6,25; 100/0/0 → 7,5), FT-16 geçici → karar → kesin, eğitmen kararının ölçümden önce gelmesi, ağırlığı 0 olan pay, hiç test geçmeyen kod, bekleyen çalıştırma, derleme hatası.
- FT-15 uçtan uca (gerçek gcc ve veritabanı): aynı kod (testlerin ağırlıkça yarısı geçiyor, karmaşıklık uyumlu) varsayılan ağırlıklı sınavda 6,5, 50/25/25 sınavda 7,5 aldı.
- FT-16 uçtan uca: zaman sonucu "Belirlenemedi" yapıldı (ölçüm gürültüsüne bağlı kalmamak için veritabanında), puan 8,5 ve geçici göründü; eğitmen "uyumlu" deyince 10 ve kesin oldu; iki karar da loglandı; öğrenci 403, olmayan çalıştırma 404, ölçülmemiş çalıştırma 409 aldı.
- FT-10 güncellendi: kısmi çözüm artık 5 değil 6,5 alır (karmaşıklık payları eklendiği için).

**Açık kalanlar:**

- **F5'ten kalan kararsız test:** `CodeComplexityApiTests.Validate_ComparesMeasuredWithExpected` 7 tam çalıştırmanın 2'sinde başarısız oldu. (F7'de nedeni bulundu ve düzeltildi; bkz. F7.)
- Gerçek "Belirlenemedi" ölçümüyle uçtan uca puanlama denenmedi; test bu durumu veritabanında kurar.
- Bekleyen kararların sınav genelinde topluca listelendiği bir ekran yok; eğitmen geçici puanlı öğrencileri sonuç listesinden "(geçici)" yazısıyla bulur.
- **Ekranlar göz ile denetlenmedi.**

## F7 — Raporlama (2026-12-11)

**Kararlar:**

- Grafikler **ScottPlot.Avalonia 5.1.59** ile çizilir (MIT lisanslı, Avalonia 12 ile uyumlu). Paket yalnızca eğitmen uygulamasına eklendi.
- **K10:** raporların Excel/PDF olarak dışa aktarılması şimdilik yok (tasarımda isteğe bağlı).

**Sunucu:** `ReportService`, iki uç nokta (yalnızca eğitmen; taslak sınavda 404):

- `GET /api/exams/{id}/reports/complexity` — kod değerlendirme raporu (tasarım 17.2). Her öğrenci–kod sorusu için tek satır:
  - derleme (başarılı/başarısız, hata ve uyarı sayısı, ilk hata);
  - testler (ağırlıklı geçen/toplam, her testin durumu, süresi ve tepe belleği; gizli testler dahil);
  - zaman ve bellek karmaşıklığı (ölçülen, R², uyum; eğitmen kararı varsa o);
  - puan payları (test + zaman + bellek), toplam, geçici mi kesin mi;
  - deneme sayısı ve ilk başarılı derleme zamanı.
- `GET /api/exams/{id}/reports/class-stats` — sınıf raporu (tasarım 17.3). Değerler F1'deki `v_exam_class_stats` ve `v_submission_summary` view'larından okunur:
  - katılan / şubedeki öğrenci, ortalama, medyan, en yüksek, en düşük, ortalama geçen test oranı;
  - zaman ve bellek uyum oranları, "Belirlenemedi" sayıları;
  - soru bazında başarı oranı, kod sorularında ortalama süre ve tepe bellek;
  - öğrenci bazında puan, doğru sayısı, test oranı, süre, bellek, uyum;
  - kod sorusu başına ölçülen karmaşıklık sınıfı dağılımı.
- Raporlar yalnızca teslim edilmiş gönderimleri kapsar; sınavı çözmeye devam eden öğrenci sayılmaz.

**Eğitmen uygulaması:** Sonuçlar ekranına "Kod raporu" ve "Sınıf raporu" düğmeleri eklendi.

- Kod raporu: satır listesi; seçilen satırın ayrıntısı ve n–süre, n–bellek grafikleri (her n için en kısa süre ve medyan bellek, yani sunucudaki tahminle aynı özet).
- Sınıf raporu: özet, puan dağılımı histogramı, soru bazında başarı grafiği, karmaşıklık dağılımı grafiği, soru ve öğrenci tabloları.

**F5 düzeltmesi (yanlış "O(1), uyumlu" kararı):**

- Kararsız testin nedeni bulundu: bilgisayar yüklüyken 5 saniyelik ölçüm bütçesi küçük n'lerde bitiyordu. O(n) bir döngü küçük n'de fark edilmeyecek kadar hızlı olduğundan sonuç "O(1)" çıkıyor ve O(1) beklenen soruda **uyumlu sayılıyordu**. Bu, öğrenciye hak etmediği karmaşıklık puanı verebilirdi.
- Düzeltme: "sabit" kararı artık yalnızca ölçüm n üst sınırına veya girdi boyutu sınırına kadar sürdüyse verilir. Aksi halde sonuç "Belirlenemedi" olur ve puan eğitmen kararına kalır (F6).
- Yan etki: çok yüklü bir sunucuda gerçekten O(1) olan çözüm de "Belirlenemedi" çıkabilir. Bu durumda öğrenci puan kaybetmez, yalnızca eğitmen kararı gerekir.

**Doğrulama:** 0 hata, 0 uyarı. Son üç tam çalıştırmada 689 testin hepsi geçti (sunucu 583, Runner 106), 1 elle çalıştırılan kalibrasyon testi atlandı. Düzeltmeden önceki iki tam çalıştırmada kararsız test iki kez başarısız olmuştu.

- **FT-17** (gerçek gcc ve veritabanı): 4 öğrenci (tam, kısmi, çıktısız, derlenmeyen kod) teslim etti, 1 öğrenci katılıp teslim etmedi. Rapordaki ortalama, medyan, en yüksek/düşük, şube mevcudu, soru başarı oranı, zaman/bellek uyum oranları, Belirlenemedi sayısı ve ortalama test oranı, tablolardan ayrıca hesaplanan değerlerle aynı çıktı.
  - Not: PostgreSQL `round()` ortadaki değeri yukarı yuvarlar (4,125 → 4,13); C#'ın varsayılanı 4,12 verir. Test PostgreSQL kuralıyla karşılaştırır.
- Kod raporu testi: derleme hatası sayısı ve ilk hata, gizli test durumu, puan payları (3,5 + zaman + bellek = toplam), deneme sayısı.
- Yetki testi: öğrenci 403, taslak sınav 404.
- Ekran testleri: puan histogramı, grafik verisi (en kısa süre, medyan bellek, zaman aşımı atlanır), satır ve ayrıntı metinleri, sınıf özeti.
- Tahmin edici testleri: düz ölçüm tam aralıkta O(1), bütçe erken bittiyse Belirlenemedi; büyüyen ölçüm bütçe bitse de korunur.

**Açık kalanlar:**

- **Ekranlar ve grafikler göz ile denetlenmedi.** Grafiklerin çizimi (ScottPlot) otomatik testlerle denenmedi; yalnızca grafiklere giden veri test edildi.
- n–süre grafiğinde yalnızca ölçülen noktalar var; tasarımdaki "uyan model eğrisi" çizilmedi (model katsayıları veritabanında saklanmıyor).
- Raporlar dosya olarak dışa aktarılamıyor (K10).

## F8 — Entegrasyon ve teslim (2026-12-11)

**FT-18 (60 öğrenci aynı anda "Çalıştır"):** geçti. Sistem çökmedi, 60 çalıştırmanın hepsi tamamlandı, öğrenciye kuyruk sırası gösterildi (en büyük 40). Ayrıntılı sayılar [final-rapor-calisma-notlari.md](final-rapor-calisma-notlari.md) bölüm 4'te.

- Test sonucu öğrenciye ortalama 15,7 sn, en geç 42,1 sn içinde ulaştı (kuyrukta bekleme dahil). Derleme ve test işleminin kendisi %95 1,4 sn.
- Karmaşıklık tahmini ortalama 29,1 sn, en geç 55,7 sn içinde ulaştı.
- Teslimden sonra resmi değerlendirmeler 3 sn'de bitti; 60 puanın hepsi doğru.

**Değişiklikler:**

- **K6 — "Testler önce gelsin":** derleme ve test sonuçları kaydedilip hemen öğrenciye gönderilir. Karmaşıklık ölçüm bitince ayrıca gelir; öğrenci ekranında bu arada "Karmaşıklık ölçülüyor…" yazar. Öğrenci beklerken yeniden çalıştırabilir. Resmi değerlendirmede puan ölçüm bitene dek "geçici"dir.
- Ölçüm sonucu yazılamadıysa (ör. sunucu ölçüm sırasında kapandı) eğitmen yine karar verebilir; sistem "Belirlenemedi" kaydı açar.
- **Hata düzeltmesi:** teslimde resmi değerlendirme veritabanına yazılmadan puan hesaplanıyordu; bekleyen kod "kesin" puan alıyordu. Düzeltildi, test eklendi.
- **Hata düzeltmesi:** süre sınırı artık bitmiş program için işlemci süresiyle değerlendirilir. Yüklü bilgisayarda bekleme yüzünden doğru programa "süre aşımı" verilmiyor. İşlemci kullanmadan bekleyen program en geç sınırın 4 katında kesilir. Tam test çalıştırmasında bu yüzden bir kez başarısız olan FT-08 testi bu hatayı göstermişti.
- Sunucu açılışta kullandığı C derleyicisini yazar; gcc bulunamazsa uyarı verir.
- README'ye gcc kurulum adımı (MSYS2) ve `Runner:GccPath` ayarı eklendi; yük testi betiği gcc'yi kendisi bulur.
- Final raporu için çalışma notları: [final-rapor-calisma-notlari.md](final-rapor-calisma-notlari.md).

**Doğrulama:** 0 hata, 0 uyarı. Son iki tam çalıştırmada 693 testin hepsi geçti (sunucu 585, Runner 108), 1 elle çalıştırılan kalibrasyon testi atlandı.

- O(n)'i O(1) beklenen soruda "uyumsuz" bulan test, yüklü makinede bir kez O(n log n) tahmin etti. Ölçüm bu iki sınıfı güvenilir ayıramıyor; test artık ikisini de kabul ediyor, "uyumsuz" kararını yine denetliyor.

**Açık kalanlar:**

- **Sınıf ortamında gerçek bilgisayarlarla deneme yapılmadı.** Yük testi tek bilgisayarda yapıldı; WiFi ve öğrenci bilgisayarları kapsanmadı. [Deneme listesi](laboratuvar-deneme-listesi.md) laboratuvarda uygulanmalı.
- Final ekranları göz ile denetlenmedi.

## F9 — Ekran kontrolü düzeltmeleri (2026-12-11)

Yayımlanmış uygulamalar ekranda tek tek denendi; görülen sorunlar düzeltildi.

- **Karmaşıklık uyumu:** O(n) ile O(n log n) ölçümle güvenilir biçimde ayrılamıyor (tekrarlı ölçüm aralıkları örtüşüyor). `ComplexityAnalyzer.Matches` artık O(n) beklenirken O(n log n) ölçülmesini "uyumlu" sayar; eğitmenin doğrulama metni bunun nedenini yazar. Test: `ComplexityMatchTests`.
- **Öğrenci kod editörü:** hazır C++ renkleri açık zemin içindi, koyu temada anahtar kelimeler okunmuyordu. Koyu temada okunur renkler kullanılır (`EditorHighlighting`); her rengin siyah zemindeki kontrastı ≥ 4,5:1 diye test edilir.
- **Kod değerlendirme raporu:** zaman/bellek hücreleri kısaltıldı (R² ipucunda ve ayrıntıda), hücreler arasına boşluk ve kesilen metinler için ipucu eklendi.
- **Grafikler:** öğrenci sayısı gösteren grafiklerde eksen yalnızca tam sayı gösterir.
- **Sonuç ayrıntısı:** öğrencinin kod cevabı kod yazı tipiyle gösterilir.
- **Yükleme:** soru bankası ve kayıtlı sınav düzenleyicisi, veri gelene kadar "0 soru" yerine "Yükleniyor…" yazar.
