# GitO Merge Lab • UE 5.8 canlı test kaydı

## 17 Aralık 2026 · AI-08, AI-09 ve AI-10

- [Widget ve Animation Blueprint](blueprints08.md) ile [Data Asset, Material Instance ve Data Table](assets08.md) önizlemeleri ayrı Unreal süreçlerinde kontrol edildi. Silme/düzenleme engeli korundu. Son masaüstü paketiyle Blueprint dışındaki üç türün 17 kontrolü yeniden geçti. Stage deneyi yalnızca özel test derlemesinde bu türleri etkinleştirdi.
- [OFPA analizi](level09.md) iki aynı etiketli ışığı ayırdı. Yinelenen ve uyuşmayan GUID reddedildi. CLI harita gruplaması ve salt okunur ekran sınandı.
- [İzole sahne deneyi](light10.md) sadece iki aktör paketini değiştirerek renk ve yoğunluğu korudu. Eksik bileşen ve eşzamanlı kaydedilmemiş düzenleme kontrolleri iki farklı GUID kümesiyle geçti. İkinci deneyde kaynak deponun index kayıtları korundu.
- Windows x64 AOT derlendi. 50 merge, 14 Git geçmişi ve 57 kimlik doğrulama kontrolü geçti. Kanban revizyon 10 geçişi özel açıklama, not ve elle taşınan kart durumunu korudu.

## 17 Aralık 2026 · AI-07 ve AI-08

- [GitO 0.2.1 paket denetimi](UE58-021.md) kapsamında beş Blueprint senaryosu, 14 Unreal çıkışı ve altı gerçek Git LFS kontrolü geçti.
- Geliştirme derlemesinde [CLI testi](cli_release.py) iki izole klonda geçti. Karma adayın 19 değeri yeniden açıldı. Değişen gerekçe ve hatalı özet reddedildi. Kesintiden geri dönüş ve yalnızca onaylanan paketin stage edilmesi doğrulandı. Diğer yedi çatışma ile ilgisiz index kaydı korundu.
- 44 merge, 14 Git geçmişi ve 57 kimlik doğrulama kontrolü geçti. Windows x64 AOT derlendi. Avalonia Headless ile gerçek oturum kayıtlarında gerekçe, sonuç, geçmiş ve oturum değişiminde özetin temizlenmesi doğrulandı.
- [Beş ek örnek](MATRIX.md) CLI ile analiz edildi. DT_Fixture için doldurulmuş plan manuel incelemede durdu. Çalışma dosyası ve index değişmedi. [Beş aşama düzeni](cli_stages.py) geçici bir index üzerinde doğrulandı.

## 16 Aralık 2026 · GitO 1.0.1 Team Preview 1

[Taşınabilir ZIP](../../artifacts/GitO-1.0.1-preview.1-win-x64.zip) · [Ekip kılavuzu](../TEAM_PREVIEW.md) · [CLI kullanımı](../CLI_AGENT.md)

Windows x64, Unreal Engine 5.8 BuildId 55116800, GitBlueprintMerge 0.2.0, protokol 2. ZIP SHA-256 `54ef9223956c33f2202d449d82ec486cdef422756968f70e0b057ecc759e406c`. Önceki paket ve kurulu eklenti korunuyor.

Kanıt klasörü [TeamPreview16 / run-p5s_n9s0](file:///C:/UnrealTest/GitORegression/TeamPreview16/run-p5s_n9s0/Evidence/). Genel sürüm için [kabul durumu](file:///C:/UnrealTest/GitORegression/TeamPreview16/run-p5s_n9s0/Evidence/release.json) pending. Dokuz kontrolün yedisi kayıtlı. Yerleşik dört dosyalı merge test sürümünde devre dışı. Üretim projesinin tüm bağımlılıkları doğrulanmadı.

| Kontrol | Sonuç ve kapsam |
|---|---|
| Regresyon | 26/26 senaryo, 67/67 beklenen Unreal çıkışı, 8 paket, 24 Git LFS aşaması. summary.md ve summary.json. |
| Pencere | Cancel ve X boş sonuçla kapandı. Karma seçim, tekrar açma ve 19 alanın karşılaştırması geçti. shutdown-tested.json. |
| AOT | ManualPreview klonunda Keep all ours ve Intensity için Take theirs. 3 seçim ve 16 otomatik değişiklik. Git LFS işaretçisi adayla eşleşti. Diğer index girdileri korundu. Unreal yeni Config/DefaultInput.ini üretti, stage edilmedi. aot-proof.json. |
| PIE | AOT çıktısı MergeLab haritasında BeginPlay ve ready iletilerini verdi. Simülasyon ve editör temiz kapandı. PIE/pie.log. |
| Hata yolları | Gerçek paketlerle 50, sentetik girdilerle 36 kontrol. Disk doluluğu ve hatalı çıkış kodları enjekte edildi. Windows kilitleri ve eksik LFS nesnesi gerçek. guard.log ve synthetic.log. |
| CLI | cli-release.json içinde 8 uçtan uca kontrol. Özel index yazımı sırasında işlem kesildi. Dış değişiklik kurtarmayı durdurdu. Özgün dosya geri geldi. Kesinti kopyası yedekte korundu. Onaylı önizleme tekrar uygulandığında diğer yedi çatışma ve staged dosya korundu. Commit yok. |
| Temiz klasör | install.json ve final-preview.json. 18 dosya özeti doğrulandı. İlk arşivde bitiş olayı ile işlem kapanışı yarıştı. Son sürümde CLI kapanışı gördüğünde günlüğü yeniden okuyor. ZIP'ten çıkarılan CLI ile 61 sorgu ve More → AI Merge paneli doğru sonucu gösterdi. |

### Yeniden çalıştırma

Test edilecek iki ikiliyi boş bir Client klasörüne yerleştirin. Masaüstünü `-p:TeamPreview=true -p:Version=1.0.1-preview.1` ile NativeAOT yayımlayın. CLI için aynı parametrelere `--self-contained true -p:RuntimeFrameworkVersion=10.0.16 -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true` ekleyin. Eklenti Client/UnrealPlugins/5.8/GitBlueprintMerge altında olmalı. Önce regression.py ve shutdown.py çalıştırın. cli_release.py yalnızca tamamlanmış test deposunu klonlar. Yeni klonun .git/release-test.json kaydını paketleme betiğine verin. [Paketleme betiği](package-preview.ps1) yalnızca ekip önizlemesi içindir.

```powershell
python unreal/lab/cli_release.py "$root/Client/gito-cli.exe" $run $root
python unreal/lab/acceptance.py $run
./unreal/lab/package-preview.ps1 -Run $run -CliEvidence "$clone/.git/release-test.json"
```

## 16 Aralık 2026 · Ek kontroller ve AI-01

İzole test kökü `C:/UnrealTest/GitORegression`. Aşağıdaki sonuçlar ayrı çalıştırmalardan geldi. Mevcut release.json ve kurulu 0.1.0 değişmedi.

- **Yerleşik Unreal -diff** · [Kanıtlar](file:///C:/UnrealTest/GitORegression/Native16/Evidence). Cancel kod 0 ve boş çıktı verdi. Accept Source sırasında UnrealEditor-Merge / ReplaceBlueprint erişim ihlaliyle kapandı, kod 3. Finish Merge kod 0 ve 41.166 bayt üretti ancak /Temp/Diff/MergeTool-Right için Packages Failed To Save bildirimi verdi. GitO denetimi üç kaydı da yeniden okudu ve hiçbirini uygulamaya göndermedi. Temiz yerleşik çıktı ile canlı onay ve ret doğrulanamadı. Bu akış 0.2.0 eklentisinin karma kayıt testinden ayrı.
- **Dosya güvenliği** · [44 kontrol](file:///C:/UnrealTest/GitORegression/Native16/guard-final.log) geçti. Gerçek LFS deposu, karma UE paketi, salt okunur Windows hedefi, dosya ve index kilitleri kullanıldı. Kısmi geçici dosyaya yazıldıktan sonra disk doluluğu ve erişim reddi hataları enjekte edildi. Fiziksel disk doldurulmadı.
- **NativeAOT** · GitO SHA-256 `1D0757AD93B30C1E7301CA7BD82B8EE6A427EAE012FA65E4506A6AC4B09D9415`. Release win-x64 yayını uyarısız. ILCompiler 10.0.16, yerel DataGrid 11.3.13 ve kapalı jenerik arayüz araması kullanıldı. Avalonia 11 düzenleme API'si için CS0618 yalnızca ilgili kodda bastırıldı. UE Backups ekranı üç kayıttan yalnız geçerli depo paketini gösterdi. Base geri yüklendi, önceki Ours yedeklendi, index blob kimliği `567dcc1dcafa75c9336fae0f8b6dee4f28a58541` kaldı.
- **CLI** · [Canlı test](file:///C:/UnrealTest/GitORegression/Native16/smoke.log) sekiz paket ve 24 LFS kaydını kontrol etti. Eski, eksik, yinelenen, fazladan ve geçersiz seçimler reddedildi. Ters sırada üç kararla Intensity Theirs, diğerleri Ours seçildi. Doğrulama geçti, çalışma paketleri ve index aynı kaldı. Ayrı bir karma önizleme [PIE simülasyonunda](file:///C:/UnrealTest/GitORegression/Pie16/pie.log) BeginPlay ve ready iletilerini verdi ve temiz kapandı. Üretim projesinin tüm bağımlılıkları bu denemeye dahil değildi.

Tekrar için `$run` sekiz çatışmalı test deposunu, `$native` yukarıdaki Native16/Evidence klasörünü göstermeli.

```powershell
dotnet run --project tests/UnrealMergeRegression -c Release -- --live "$run/Evidence/shutdown-mixed-nb0rjrjf" --native $native
dotnet build cli -c Release
python unreal/lab/cli_smoke.py cli/bin/Release/net10.0/gito-cli.exe $run
```

## 16 Aralık 2026 · Kapanış, Git LFS ve AOT

**0.2.0 adayında eski kapanış çökmesi tekrarlanmadı.** 0.1.0 ile çöken BP_Fixture girdilerinde Keep all ours, ardından yalnızca Light için Take theirs ve Merge seçildi. [Editör günlüğü](file:///C:/UnrealTest/GitODecisions/run-ycvax8tz/Evidence/live-444d6f/live.log) ve [yeniden açılan değerler](file:///C:/UnrealTest/GitODecisions/run-ycvax8tz/Evidence/live-444d6f/dump.log) kaydedildi. Editör, doğrulama ve yeniden okuma çıkış kodları 0. Health 150, Intensity 2000, Speed 450, Armor 5, Ammo 30 ve Ours: BeginPlay korundu.

Yeni Git LFS deposunda [26/26 senaryo](file:///C:/UnrealTest/GitORegression/client-d4a942b7e7fa/run-t7ui0zv8/Evidence/summary.md) geçti. 67 Unreal çağrısı beklenen kodlarla çıktı. Sekiz paketin 24 index kaydı ve çalışma dosyaları korundu. [Pencere testleri](file:///C:/UnrealTest/GitORegression/client-d4a942b7e7fa/run-t7ui0zv8/Evidence/shutdown-results.json) aynı DLL ve girdilerin kopyalarıyla ayrı projelerde çalıştı. Cancel ve X çıktı üretmedi. Karma kayıt ayrı süreçte doğrulandı. Üç pencere de kod 0 ile kapandı.

**Ayrı Windows AOT testi.** İlk istemci, çalışma kopyasına Ours çıkarıldığında çözümlenmemiş paketi metin işaretçisi olmadığı için çözüldü gösterdi. QueryConflictFileState düzeltmesinin ardından aynı üç index kaydıyla Binary ve Merge in Unreal göründü. Düzeltilmiş istemci SHA-256 `F8A090DE14EFE85E6057DDBAC30B27F7F9BD82EF54DB44550CFBC7E275F8BCC8`. Ayrı data klasörüne kopyalanan eklentinin özeti adayla aynıydı.

GitO üzerinden karma seçimle 3 karar ve 16 otomatik değişiklik uygulandı. [Oturum ve yedek](file:///C:/UnrealTest/GitORegression/aot2-444d6f/data/UnrealBackups/28792cb4b86c4e1f98b421d0fae7f5e0/) korundu. Yalnız BP_Fixture stage edildi. 48.759 baytlık sonuç ile LFS kaydının SHA-256 değeri `ac995c23a9e1f98aa2d295936e22d9a45f139eb88b779c962fe37cba380d3f65`. Unreal'ın oluşturduğu Config/DefaultInput.ini stage edilmedi. Commit oluşturulmadı.

[Gerçek paketlerle 29 kontrol](file:///C:/UnrealTest/GitORegression/aot2-444d6f/guard-live.log) ve sentetik 21 kontrol geçti. Gerçek kapanışlardan ayrı olarak 1, 3 ve -1073741819 çıkış kodları rapor okuyucusunda simüle edildi. Aday ve rapor korundu, index ve hedef değişmedi.

**Dağıtım bekliyor.** [Kabul formu](file:///C:/UnrealTest/GitORegression/client-d4a942b7e7fa/run-t7ui0zv8/Evidence/release.json) yalnızca aynı turdaki kapanış ve dizi kanıtlarını içerir. Sonradan derlenen AOT istemcisinin sonuçları bu kimliğe aktarılmadı. Yayın öncesi son istemciyle kabulü tekrarla. Derlemede Microsoft.DotNet.ILCompiler 10.0.11 için NU1903 ve Avalonia.Controls.DataGrid için IL3053 uyarıları görüldü.

## 16 Aralık 2026 · İzole 0.2.0 adayı

Win64 BuildId `55116800`, rapor protokolü 2. Kurulu ve dağıtılan DLL değiştirilmedi. Unreal yükleme günlüğü izole adayı gösterdi.

- DLL SHA-256 `D92163C63C82C4638817C653FE7D34EA71AF59C55613267246A324ECD963ED5B`
- [Yerel test özeti](file:///C:/UnrealTest/GitODecisions/run-ycvax8tz/Evidence/summary.json) · Tekrar çalıştırmak için proje kökünde `python -B unreal/lab/decisions.py --plugin "<aday>/GitBlueprintMerge.uplugin"` kullan.
- Hatalı grup, yinelenen anahtar, aralık dışı numara, bilinmeyen taraf, yanlış JSON türü ve iki karar kaynağı birlikte verildiğinde çıkış 2 ve çıktı yok. Boş plan çıkış 1 ile kararı bekledi. Geçerli plan çıkış 0 ile paket üretti.
- DA_ArrayFixture iki yönde kaydedildi, doğrulandı ve yeniden okundu. M0_Ours, M1_Ours, bağımsız animasyon ve mesh değişiklikleri ile eklenen eleman korundu. 3. indeks seçilen tarafla eşleşti.
- `dotnet run --project tests/UnrealMergeRegression -c Release` ile 15 kontrol geçti.

Bu dar kapsamlı commandlet turu etkileşimli kaydetme ve iptal sonrası kapanışı, tam LFS matrisini veya yayın paketini doğrulamaz. Yayın beklemede.

## 15 Aralık 2026 · Önceki eklentiler

15 Aralık 2026 • Windows x64 • UE BuildId 55116800 • Git LFS 3.7.1

**Yayın kararı beklemede.** Bu kayıt 0.1.0 eklentileri ve ilk Faz 1 istemcisiyle yapılan çalışmaya aittir. Aşağıdaki gözlemler, sonradan yazılan C++ ve C# değişikliklerinin test sonucu değildir.

## Test ortamı

- [Demo proje](file:///C:/UnrealTest/GitOMergeLab/GitOMergeLab.uproject) içinde Base, Ours ve Theirs sürümlerinden oluşan 24 gerçek paket var. Kaynak kopyalar Evidence/fixtures içinde. Content altında ise sekiz sonuç ve MergeLab haritası var.
- [Ayrı çatışma deposunda](file:///C:/UnrealTest/GitOLiveConflict/) 8 UU ve 24 index kaydı ile başlandı. Etkileşimli işlem sonrasında BP_Fixture stage edildi, 7 UU kaldı. Bu kopyadaki çözümlenmemiş LFS dosyaları metin içerebilir. Harita ve Play için temiz demo kullanılmalı.
- [Komut süreleri ve çıkış kodları](file:///C:/UnrealTest/GitOMergeLab/Evidence/runs.jsonl) her başlatmayı kaydeder. Çalıştırma sayısı başarılı test sayısı değildir. Komut satırı ve etkileşimli editör sonuçları ayrı değerlendirilir.
- Kurulu DLL SHA-256 değeri `19D4B4262681FB3ED240039671EAE2C5A668F9FF0508AE6AC7577B69E8CCF82B`. Paketli DLL SHA-256 değeri `9364E3D48A6BAB0D725F36C2FEAB882A5437EC84A6B3B334A90515B79E41A7F1`. Sürüm etiketi ve BuildId tek başına davranış eşitliğini göstermedi.

## İlk analiz

| Senaryo | Bağımsız değişiklik | Çatışma | Gözlem |
|---|---:|---:|---|
| BP_Fixture | 16 | 3 | Health, ışık yoğunluğu ve BeginPlay metni |
| WBP_Fixture | 5 | 0 | Otomatik çıktı yazıldı |
| ABP_Fixture | 4 | 0 | Otomatik çıktı yazıldı |
| DA_Fixture | 3 | 1 | LoadFilter |
| DA_ArrayFixture | 5 | 1 | Kurulu sürümde yalnızca 3. indeksin AnimBlueprint değeri |
| DA_ShiftFixture | 0 | 1 | Eleman eklenip sıra değiştiğinde tüm dizi kararı |
| DT_Fixture | 5 | 1 | C satırının silinmesi ve düzenlenmesi |
| MI_Fixture | 5 | 1 | Roughness |

Kurulu DLL ile sekiz girdinin her biri için analiz, Ours ve Theirs komutları çalıştırıldı. Karar gereken altı analiz çıktı yazmadan kod 1 döndürdü. İki temiz analiz çıktı yazdı. İki tarafın seçildiği 16 çalıştırma çıktı üretti. Paketli DLL ile sekiz Theirs raporunun yedisi kurulu DLL raporuyla aynıydı. Bu karşılaştırma bütün paketlerin her özelliğinin eşit olduğunu kanıtlamaz.

## P0 • Kaydın ardından editör çökmesi

1. GitO içinden BP_Fixture için Merge in Unreal açıldı. Üç seçim yapılmadan Merge pasifti.
2. Keep all ours seçildi. Işık için Take theirs ile karar değiştirildi. [Karar ekranı](file:///C:/UnrealTest/GitOMergeLab/Evidence/choices.jpg)
3. Merge işlemi sonucu kaydetti. [Editör logunda](file:///C:/UnrealTest/GitOMergeLab/Evidence/live-BP.log) 20:35:37 UTC kaydını 20:35:38 UTC anında Array.h satır 1339 hatası izledi. İndeks -1073741825, dizi boyutu 0. Yığında GitBlueprintMerge ve CoreUObject var. Editör kod 3 ile çıktı. Semboller olmadan hatalı C++ satırı kesinleştirilemedi.
4. Eski istemci yazılmış rapora güvenerek sonucu stage etti. LFS index kaydı 48.578 baytlık paketi gösterdi. Yedek ise 260 baytlık LFS çatışma metniydi. Tek başına bu yedek geçerli bir Blueprint değildir.
5. [Yeniden okuma](file:///C:/UnrealTest/GitOMergeLab/Evidence/live-dump.log) Health 150, Intensity 2000, Speed 450, Armor 5 ve Ammo 30 değerlerini doğruladı. [PIE görüntüsü](file:///C:/UnrealTest/GitOMergeLab/Evidence/pie.jpg) ve [editör logu](file:///C:/UnrealTest/GitOMergeLab/Evidence/editor-final.log) Ours: BeginPlay ve Ours: ready mesajlarını gösterdi. Bu çalıştırmada PIE başlangıcı 0,106 saniyeydi. Harita kontrolü 0 hata ve 0 uyarı verdi. Başlangıçta iki LogAutomationTest Condition failed kaydı da var. Bunların kök nedeni kesinleştirilmedi.

## P0 • Dizi kararında bağımsız düzenlemeler kayboluyor

Aynı Base, Ours ve Theirs girdileri üzerinde Theirs seçildi. [Kurulu sürüm](file:///C:/UnrealTest/GitOMergeLab/Evidence/dump_DA_ArrayFixture.log) M0_Ours ve M1_Ours değerlerini korudu. [Dağıtılan sürüm](file:///C:/UnrealTest/GitOMergeLab/Evidence/pack_DA_ArrayFixture.log) tüm SkeletalMeshes alanını tek karar olarak sundu ve M0, M1 değerlerini yazdı. Fark gerçek paketler yeniden açıldığında da mevcut.

## Sınırlar ve diğer gözlemler

- [Kopyalama denemesi](file:///C:/UnrealTest/GitOMergeLab/Evidence/copy.log) üç düğümden ikisini kopyaladı. Eksik grafik ve dolu pinler için elle müdahale uyarısı verdi. Tam kopyalama başarılı sayılmadı.
- Tek seçimli eksik BP kararı kod 1, doğrudan World paketi ve LFS çatışma metni kod 2 döndürdü. Çıktı yazılmadı. Bu deneme One File Per Actor akışını kapsamıyor.
- [Git ve LFS güvenlik kontrolleri](file:///C:/UnrealTest/GitOMergeLab/Evidence/live-safety.txt) yedekleme, işaretçi reddi, kilitli index, dış düzenleme, stage edilen SHA-256 ve diğer yedi çatışmanın korunması için geçti. Bunlar GitO arayüzünü kullanmadan gerçek paketle çalıştı.
- Canlı birleşim yalnızca Blueprint üzerinde tamamlandı. Diğer assetlerdeki sonuçlar komut satırı kapsamındadır. Son PIE durdurma ve editör kapanışı kullanıcı kontrolü devraldığı için doğrulanmadı.

## Son test turunda beklenen sonuçlar

1. İzole 0.2.0 derlemesi ile temiz oturum, iptal, yeniden deneme, tek tek karar, toplu karar, elle düzenleme ve kaydetme sonrası kapanış kodunu kaydet. Aynı denemeyi eski paketle karşılaştır.
2. Kayıttan sonra hatalı çıkışta çalışma dosyası ve index değişmemeli. Aday, rapor ve log korunmalı. Temiz çıkışta doğrulama yanlış ad, bozuk paket veya derleme hatasını reddetmeli.
3. Bağımsız dizi alanlarını iki yönde yeniden açıp kontrol et. Sıra değişiminde tüm dizinin değişeceği seçimden önce görünmeli. Eski raporun riskli bütün alan kararı otomatik yazılmamalı.
4. Diğer yedi tipin arayüzünü, yerleşik diff, disk doluluğu, kilitli index, yetersiz izin, dış düzenleme, LFS eksik obje ve eşzamanlı oturumları dene.
5. Test araçlarından branches.py ve demo.py ilk kurulum için hazırlanmıştır. Kullanılmış demo üzerinde tekrar çalıştırma. Her yeni turda temiz bir kopya ve ayrı kanıt dizini kullan.
