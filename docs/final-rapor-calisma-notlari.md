# Final Raporu Teknik Çalışma Notları

Hazırlanma: 11.12.2026. Kaynaklar: Sistem Tasarımı v2.0 (FR-01 – FR-15, FT-01 – FT-18), depo dalları `f1` – `f8`, 10–11.12.2026 test çalıştırmaları ve yük testi çıktısı. Aşama aşama ayrıntı: [final-durumu.md](final-durumu.md).

**Bu dosya rapor metni değildir, ham nottur.** Ders PDF'ine göre öğrencilerce hazırlanmadığı anlaşılan ve doğrudan yapay zekâ ile oluşturulduğu tespit edilen raporlar değerlendirmeye alınmaz. Raporu kendi cümlelerinizle yazın; burada anlamadığınız bir şeyi rapora koymayın. Demoda kodun herhangi bir kısmını açıklamanız istenebilir.

Durum sözlüğü: **Geçti (otomatik)** = xUnit testi veya yük testi aracı; **Yapılmadı** = gerçek sınıf ortamında denenmedi; **Göz ile denetlenmedi** = ekran yalnızca ViewModel testleriyle denendi.

---

## 1. Final isterleri ve karşılayan bileşenler

| FR | İster | Bileşen (dosyalar) | Kanıt |
|---|---|---|---|
| FR-01 | C programlama sorusu oluşturma | `CodingQuestionEditorView/ViewModel` (InstructorApp), `CodingQuestionService`, `CodingQuestionsController` | FT-05 |
| FR-02 | Öğrenci kod editörü | `CodeQuestionView/ViewModel` (StudentApp, AvaloniaEdit), otomatik kayıt | F4 testleri |
| FR-03 | C kodunun derlenmesi | `Runner/Compilation/GccCompiler`, `SourceScanner` (yasaklı çağrılar) | FT-01, FT-02 |
| FR-04 | Derleme hatalarının gösterilmesi | `DiagnosticParser`, `compile_diagnostics` tablosu, editörde satır | FT-02 |
| FR-05 | Test case yönetimi | `test_cases`, `PUT/POST/DELETE` test case uç noktaları, sürümleme | FT-05 |
| FR-06 | Testlerle doğrulama; geçen testlerin gösterilmesi | `Runner/Testing/TestCaseRunner`, `OutputComparer`, `WindowsJobSandbox` | FT-03, FT-04, FT-07, FT-08 |
| FR-07 | Otomatik puanlama | `Grading/CodingGrader`, `GradingService` | FT-10, FT-15 |
| FR-08 | Zaman karmaşıklığı tahmini | `Runner/Complexity/BenchmarkRunner`, `ComplexityEstimator` | FT-11 – FT-14 |
| FR-09 | Bellek karmaşıklığı tahmini | Aynı; bellek taban değeri çıkarılır | FT-11, FT-13 |
| FR-10 | Beklenen–ölçülen karşılaştırma | `ComplexityAnalyzer.Matches`, `complexity_results` | FT-15, FT-16 |
| FR-11 | Doğruluk + verimlilik puanı | `CodingGrader` formülü | FT-15 |
| FR-12 | Eğitmenin ağırlık belirlemesi | `coding_specs` ağırlık kolonları, soru formu | FT-15 |
| FR-13 | Tek raporda derleme, test, karmaşıklık | `ReportService`, `ComplexityReportView` | F7 kod raporu testi |
| FR-14 | Sınıf istatistikleri | `v_exam_class_stats`, `v_submission_summary`, `ClassReportView` | FT-17 |
| FR-15 | Entegrasyon ve dokümantasyon | Yük testi (FT-18), README kurulum, bu notlar | FT-18 |

## 2. Yöntem notları (rapordaki "yöntem" bölümü için)

- **Çalıştırma akışı:** İstek önce `code_runs` tablosuna `Queued` yazılır, kimliği `CodeRunQueue`'ya (bellek içi kanal) konur. Sunucu kapanırsa kuyruktaki işler açılışta veritabanından yeniden alınır. Derleme ve testler paralel çalışır, karmaşıklık ölçümleri süre bozulmasın diye tek tek çalışır (`ConcurrencyGate`).
- **Güvenlik:** Kod derlenmeden önce `system`, `fork`, dosya ve ağ çağrıları için taranır. Program Windows'ta Job Object ile (süre, bellek, tek süreç) sınırlandırılır. Çıktı 1 MB ile sınırlıdır.
- **Karmaşıklık ölçümü:** n = 16'dan başlayıp her adımda iki katına çıkan girdilerle program çalıştırılır (soru başına 5 sn bütçe). Süre için tekrarların en kısası, bellek için medyanı alınır. Büyüme derecesi en büyük n'lerin log-log eğiminden (Theil–Sen) okunur; O(n) ile O(n log n) birim maliyet eğilimiyle ayrılır. Sonuç bir tahmindir; güven düşükse "Belirlenemedi" denir ve karar eğitmene kalır.
- **Puan formülü:** `puan = P × (w_test × t + w_zaman × K_z + w_bellek × K_b) / 100`. Varsayılan ağırlıklar 70/15/15 (K1). Beklenen veya daha iyi karmaşıklık tam pay, daha kötüsü 0 alır (K3). "Belirlenemedi" ise puan geçicidir ve eğitmen kararıyla kesinleşir.
- **Raporlar:** Sınıf istatistikleri iki veritabanı view'ından okunur. Bu sayede rapordaki değer, aynı SQL sorgusuyla birebir doğrulanabilir (FT-17).

## 3. Final test senaryoları

| Kod | Test | Durum |
|---|---|---|
| FT-01 | `SourceScannerTests.FT01_SystemCall_IsRejected_WithLineNumber` | Geçti (otomatik) |
| FT-02 | `FT02_SyntaxError_IsReportedWithLineAndColumn_AndNotRun` | Geçti (otomatik) |
| FT-03 | `FT03_InfiniteLoop_IsTimeLimitExceeded_AndProcessIsKilled` | Geçti (otomatik) |
| FT-04 | `FT04_OneGigabyteAllocation_IsMemoryLimitExceeded` | Geçti (otomatik, yalnızca Windows) |
| FT-05 | `FT05_CodingQuestionWithFiveTestCases_IsSaved`, `FT05_LockedCodingQuestion_GetsNewVersion_AndOldTestCasesStay` | Geçti (otomatik) |
| FT-06 | `FT06_WrongTestCase_IsVisibleBeforePublishing` ve iki benzeri | Geçti (otomatik) |
| FT-07 | `FT07_CorrectSolution_OpenTestsOk_HiddenDetailsNeverSent` | Geçti (otomatik) |
| FT-08 | `FT08_WrongOutput_ShowsExpectedAndActual` | Geçti (otomatik) |
| FT-09 | `FT09_RunLimit_OnlyCompiledRunsCount` | Geçti (otomatik) |
| FT-10 | `FT10_TimeUp_GradesLastSavedCode_WithHiddenTests` | Geçti (otomatik) |
| FT-11 | `FT11_LinearSearch_IsLinearTime_ConstantMemory` | Geçti (otomatik; en fazla 3 ölçüm denemesi) |
| FT-12 | `FT12_BubbleSort_IsQuadraticTime` | Geçti (otomatik) |
| FT-13 | `FT13_MergeSort_MatchesLinearithmicTime_LinearMemory` | Geçti (otomatik; zaman bazen O(n) çıkar, bkz. sınırlar) |
| FT-14 | `FT14_NoisyProgram_IsUndetermined` | Geçti (otomatik) |
| FT-15 | `CodingGraderTests.Ft15_ScoreFollowsWeights`, `CodeGradingApiTests.FT15_…` | Geçti (otomatik) |
| FT-16 | `CodingGraderTests.Ft16_…`, `CodeGradingApiTests.FT16_…` | Geçti (otomatik) |
| FT-17 | `ReportApiTests.FT17_ClassReport_MatchesValuesComputedFromTables` | Geçti (otomatik) |
| FT-18 | `tests/ProgLab.LoadTest` (`scripts\load-test.ps1`) | Bkz. bölüm 4 |

Tam test sayıları için son çalıştırma: bkz. `final-durumu.md` F8 bölümü.

## 4. Yük testi (FT-18)

**Kurulum:** Sunucu (Release) ve 60 sanal öğrenci aynı bilgisayarda (20 mantıksal çekirdek). Geçici bir veritabanı şeması kullanıldı ve test sonunda silindi. Komut: `scripts\load-test.ps1`.

**Senaryo:** 60 öğrenci sınava katılır, cevap kaydeder, **aynı anda "Çalıştır"a basar**, sonra teslim eder. Her öğrencinin kodu farklıdır (aynı kodun ölçümü yeniden kullanılmasın diye). Kod sorusunun 3 testi vardır, biri gizlidir.

**Son çalıştırma (2026-12-11):**

| Ölçüm | Ortalama | %50 | %95 | En çok |
|---|---|---|---|---|
| "Çalıştır" isteğinin cevabı | 289 ms | 281 ms | 319 ms | 323 ms |
| Kuyruk sırası (öğrenciye gösterilen) | 19 | 18 | 37 | 40 |
| Kuyrukta bekleme | 14,3 sn | 12,0 sn | 36,3 sn | 40,9 sn |
| İşlem (derleme + test) | 1,1 sn | 1,2 sn | 1,4 sn | 2,5 sn |
| Test sonucu öğrenciye ulaşana dek | 15,7 sn | 13,1 sn | 39,1 sn | 42,1 sn |
| Karmaşıklık tahmini ulaşana dek | 29,1 sn | 28,3 sn | 53,3 sn | 55,7 sn |
| Cevap kaydı | 11 ms | 10 ms | 18 ms | 20 ms |
| Teslim | 766 ms | 808 ms | 842 ms | 843 ms |

- Hiç hata olmadı; 60 çalıştırmanın hepsi derlendi, tüm testleri geçti ve hepsinin karmaşıklığı ölçülüp bildirildi.
- Teslimden sonraki resmi değerlendirmeler 3 saniyede bitti; 60 öğrencinin puanı doğru hesaplandı.
- Sınav yayın bildirimi 61 ms'de 60 öğrenciye ulaştı; sonuç listesi 316 ms'de açıldı.

**Yük testinin bulduğu ve düzeltilen sorunlar:**

1. **Teslimde geçici puan işareti kayboluyordu.** Resmi değerlendirme kuyruğa veritabanına yazılmadan eklenip puan hemen hesaplanıyordu. Bu yüzden henüz değerlendirilmemiş kod "kesin" puan alıyordu (ilk çalıştırmada 60 puanın hepsi yanlış). Düzeltildi ve bir test eklendi.
2. **Son öğrenci test sonucunu ~1 dakika sonra görüyordu.** Karmaşıklık ölçümü güvenilir olsun diye ölçümler tek tek yapılır, testler bu ölçümü bekliyordu. Karar (K6): test sonuçları hemen gönderilir, karmaşıklık ölçüm bitince ayrıca gelir. Test sonucu için ortalama 32 sn → 16 sn, en kötü 58 sn → 42 sn.
3. **Yüklü bilgisayarda doğru programa "süre aşımı" verilebiliyordu.** Süre duvar saatiyle ölçülüyordu; yüklü bilgisayarda bekleme de süreye ekleniyordu. Artık işlemci süresi kullanılıyor; hiç bitmeyen program yine kesiliyor (en geç sınırın 4 katında).

**Yorum:** Kuyruk beklemesinin asıl nedeni karmaşıklık ölçümünün sıralı yapılmasıdır. 60 öğrenci aynı saniyede basınca en sondaki ~40 sn bekler. Gerçek sınavda öğrenciler aynı anda basmayacağı için bu en kötü durumdur. Bekleme sırasında öğrenci sırasını görür ve kod yazmaya devam edebilir.

## 5. Sınırlar (raporun "sonuç" bölümünde dürüstçe belirtin)

- **Sınıf ortamında deneme yapılmadı.** FT-18 sunucu ve 60 sanal öğrenci aynı bilgisayarda çalıştırılarak yapıldı; WiFi gecikmesi ve gerçek öğrenci bilgisayarları kapsanmadı. Tasarımın F8 kabul ölçütü ("sınıf ortamında çoklu öğrenciyle kodlu sınav tamamlanır") ancak laboratuvarda denenince karşılanmış sayılır: [laboratuvar-deneme-listesi.md](laboratuvar-deneme-listesi.md).
- **O(n) ile O(n log n) ayrımı güvenilir değil;** aradaki fark ölçüm gürültüsü kadar (8'er tekrarlı ölçümde O(n) çözümün birim maliyet artışı −%4,5…+%6,3, O(n log n) birleştirme sıralamasınınki %0,2…%6,7; aralıklar örtüşüyor). Bu yüzden F9'da ikisi puanlamada aynı aile sayılır: O(n) beklenirken O(n log n) ölçülürse "uyumlu" kabul edilir (belirsizlik öğrencinin lehine). O(n²) gibi ayrılabilen sınıflar yine ayrılır; gerekirse eğitmen kararı ölçümün yerine geçer.
- Ölçüm yalnızca geliştirme bilgisayarında kalibre edildi. Laboratuvar bilgisayarında `ComplexityCalibrationTests` bir kez elle çalıştırılmalı.
- Çok yüklü sunucuda ölçüm bütçesi erken biterse O(1) çözüm de "Belirlenemedi" çıkabilir (F7 düzeltmesi). Öğrenci puan kaybetmez, eğitmen kararı gerekir.
- Yük testi tek bilgisayarda yapıldı; ölçümler sıralı olduğundan 60 öğrenci aynı anda çalıştırınca karmaşıklık tahmini en geç ~1 dk sonra gelir.
- Linux ve macOS'ta Runner denenmedi; Linux'ta işlemci süresi yerine duvar saati kullanılır.
- Final ekranları (soru formu, öğrenci editörü, sonuç ayrıntısı, raporlar ve grafikler) **göz ile denetlenmedi**, yalnızca ViewModel testleri var.
- Raporlar dosya olarak dışa aktarılamıyor (K10: şimdilik yok).
