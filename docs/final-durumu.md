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
