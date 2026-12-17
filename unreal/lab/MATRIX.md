# GitO Unreal • Faz 2 destek matrisi

Aşağıdaki davranışlar kabul hedefleridir. [Team Preview 1 testleri](RESULTS.md) ayrı dağıtım klasöründe yapıldı. Tam sürüm kabulü bekliyor.

### CLI kapsamı

| Paket | Analiz | Önizleme ve doğrulama | CLI stage |
|---|---|---|---|
| Standart Blueprint | Üç gruplu örnek geçti | 19 değişiklik yeniden okundu | Açık hash ve stage onayıyla sınandı |
| Widget Blueprint | WBP_Fixture | 5 alan doğrulandı | Onaylı aday geçti |
| Animation Blueprint | ABP_Fixture | 4 alan doğrulandı | Onaylı aday geçti |
| Data Asset | DA_Fixture | 4 alan doğrulandı | Yalnız laboratuvarda geçti |
| Material Instance | MI_Fixture | 6 alan doğrulandı | Yalnız laboratuvarda geçti |
| Data Table | DT_Fixture | Ours = Base iken 4 alan doğrulandı. Silme/düzenleme önizlemeden önce durdu | Yalnız silmesiz laboratuvar örneği geçti |
| Harici aktör | İki aynı etiket, farklı GUID, üç sürüm | Salt okunur karşılaştırma ve izole ışık deneyi | Kapalı |
| Tek paketli harita, harici nesne | Çatışma listesi | Kapalı | Kapalı |
| Add/Add, Modify/Delete | Git aşamalarına göre sınıflandırılır | Üç girişli paket önizlemesi kapalı | Kapalı |

17 Aralık 2026 · [Blueprint testleri](blueprints08.md) ve [diğer paket testleri](assets08.md) ayrı klonlarda yapıldı. Protokol 2 Widget ve Animation türlerini aynı `Blueprint` adıyla bildiriyor. Alt türleri örnek üreticisinden biliyoruz. Bu sonuçlar tüm alt türler için otomatik karar yetkisi vermez. Standart CLI yalnızca açıkça onaylanan Blueprint adayını stage eder. Diğer türlerin deneysel derlemesi genel dağıtıma dahil edilmedi.

| Fixture | Karar grubu | Yeniden açılan pakette beklenen |
|---|---:|---|
| BP_Fixture | 3 | Health 150/80, Intensity 5000/2000, seçilen BeginPlay, Armor ve Ammo birlikte, Speed 450 |
| ABP_Fixture | 0 | Slot ayarı, değişken ve sınıf ayarı |
| WBP_Fixture | 0 | PlayButton, Title ve Score |
| DA_Fixture | 1 | LoadFilter seçimi ve bağımsız renk kanalları |
| DA_ArrayFixture | 1 | M0_Ours ve M1_Ours korunur. M2_Theirs ve M4 eklenir. 3. indeksteki animasyon seçime uyar |
| DA_ShiftFixture | 1 | Tüm dizi uyarısı ve seçilen sıralama |
| DT_Fixture | 1 | C satırının silinmesi veya düzenlenmesi, A satırındaki iki alan ve D/E eklemeleri |
| MI_Fixture | 1 | Roughness 0,7 veya 0,2. Metallic 1 ve diğer değişiklikler korunur |

## Son test turu

1. GitO proje kökünde PowerShell ile `./unreal/build-plugin.ps1 -EngineVersion 5.8` komutunu çalıştır. Çıktıdaki GitBlueprintMerge klasörünün içindeki .uplugin dosyasını kullan.
2. `./unreal/lab/prepare-client.ps1 -Plugin "<paket>/GitBlueprintMerge.uplugin"` komutu yeni bir klasörde AOT kapalı taşınabilir istemci hazırlar. SHA-256 değerlerini kaydeder. GitO regresyonlarından sonra UE komutlarını başlatır. Python 3.11+, .NET 10, Git LFS, UE 5.8 ve C++ araçları gerekir.
3. Her turda yeni bir run dizini oluşur. Evidence/summary.json ve summary.md sonuçlarını incele. Eksik veya başarısız sonuç dağıtıma uygun değildir.
4. Bu yeni istemciyi yeni run dizinini hedefleyerek aç. Her eylem için kullanıcı seçimini, çıkış kodunu, süreyi, önceki ve sonraki Git index kayıtlarını ve yeniden açılan değerleri kaydet.
5. Canlı tur ve AOT paket kontrolü başarıyla tamamlanmadan prebuilt, publish veya kurulu eklentiyi değiştirme.

## Otomasyonun sınırları

- Her asset için analiz, Ours ve Theirs koşulları bulunur. Eksik karar ve geçersiz girdi senaryolarıyla toplam 26 rapor satırı hedeflenir. Son satır LFS metnini ve yanlış asset adını ayrı komutlarda sınar.
- Yeni depodaki 24 LFS stage verisi kaynakla karşılaştırılır. Çalışma dosyaları okunabilir Ours paketlerine çevrilirken index çatışmalı kalır.
- UE sonucu yeniden açar, asset adını kontrol eder, Blueprint derler ve paket verilerini döker. Karar raporu ile kaydedilen alanlar karşılaştırılır. Örnek mesh yolları sentetiktir. Yolun korunması gerçek bağımlılığın yüklenebildiğini kanıtlamaz.
- Tek dosya .umap, World Partition, One File Per Actor, Material Graph ve çok dosyalı paketler otomatik matrisin dışında. Yerleşik pencerede GitO yalnızca paket başlığı ve özeti kontrol eder.
- Eski lab.py, branches.py ve demo.py ilk kurulum içindir. Yeni regression.py bunları çağırmaz. Hazırlık betiği uygulama penceresi açmaz ve dağıtım yapmaz.

## Blueprint penceresi ve kapanış regresyonu

İzole turda 24 index kaydı oluşturulduktan sonra aşağıdaki komutları sırayla çalıştır. Her deneme yeni bir proje klasöründe aynı DLL ve paket kopyalarını kullanır. Adayı doğrulamak için etkileşimli pencereye ek olarak iki Unreal süreci açılır.

1. `python unreal/lab/shutdown.py <run> cancel` ile açılan pencerede Cancel seç.
2. `python unreal/lab/shutdown.py <run> mixed` ile yeniden aç. Keep all ours seç, yalnızca Light bileşeninin Intensity alanında Take theirs seç ve Merge'e bas.
3. `python unreal/lab/shutdown.py <run> close` ile açılan pencereyi sağ üstteki çarpıdan kapat.
4. `dotnet run --project tests/UnrealMergeRegression -c Release -- --live <shutdown-mixed-klasörü>` ile gerçek paketleri ve raporu ayrı bir geçici Git LFS deposunda sına. Süreç hatası bu adımda çıkış koduyla simüle edilir.

Her `Evidence/shutdown-*/result.json` dosyası DLL ve girdi özetlerini, süreç sürelerini, çıkış kodlarını ve önceki/sonraki index ile çalışma dosyası durumunu içerir. Bu testlerde GitO Desktop otomatik olarak açılmaz. Masaüstü kontrolünde ayrıca `git checkout --ours` sonrası okunabilir paketin index hâlâ çatışmalıyken çözüldü olarak görünmediğini doğrula.

## Canlı kabul listesi

- [x] 0.2.0 adayıyla birleştir, seçimleri değiştir, iptal et, tekrar aç. Kapanış çökmesi yok ve çıkışlar kayıtlı.
- [ ] Hatalı çıkışta yazılı rapor olsa bile stage yapılmadı. Aday ve loglar korundu.
- [ ] Yerleşik -diff ayrı dosyaya yazdı. Boş çıktı, Cancel ve onay reddinde index ve çalışma dosyası değişmedi.
- [ ] Onaydan sonra yalnızca seçilen paket stage edildi. Aday, hedef veya index değiştiğinde işlem reddedildi.
- [x] More → UE Backups doğru depoyla sınırlı. LFS işaretçileri listelenmedi. Geri yükleme önceki dosyayı korudu ve index değişmedi. Ayrı AOT turu için [sonuçlar](RESULTS.md).
- [ ] Yetersiz alan, erişim reddi, kilitli index, bozuk paket, eksik LFS nesnesi ve eşzamanlı kaydetme durumlarında kayıp yok.
- [ ] Paketli ve kurulu DLL farkları, temiz kurulum, AOT, PIE ve gerçek bağımlılıkların yüklenmesi ayrıca doğrulandı.

## Sürüm kanıtı

İzole istemci hazırlığı otomatik aşama geçtikten sonra Evidence/acceptance.json oluşturur. Her canlı kontrol için status alanına sonucu, notes alanına gözlemi ve evidence alanına Evidence altındaki kayıt dosyasının göreli yolunu yaz. Kimlik alanlarını değiştirme. Yeni bir derleme yeni bir tur gerektirir.

Son aşamada `python unreal/lab/acceptance.py "<run-dizini>"` komutu aynı oturumun paket, istemci ve rapor özetlerini kontrol eder. release.json içindeki pending eksik canlı kanıtları, blocked başarısız bir kontrolü veya uyuşmayan kimliği, review-ready incelemeye hazır bir kaydı gösterir. Çıkış kodları sırasıyla 2, 1 ve 0. Araç kanıt içeriğinin doğruluğuna karar vermez ve otomatik dağıtım yapmaz. Formda bekleyen kontroller için `pending`, olumlu sonuç için `pass`, başarısız sonuç için `fail` kullan.

## Faz 3 canlı senaryoları

Bu liste son tur için planlandı. Henüz sonuç yok. Her adımda Base, Ours, Theirs ve yeniden açılmış sonuç paketinin değerlerini, derleme günlüğünü, süreyi ve Git index durumunu kaydet.

| Demo | İki daldaki değişiklik | Beklenen |
| --- | --- | --- |
| Fonksiyon | Bir tarafta imza ve yerel A, diğerinde yerel B | İmza ve iki bağımsız değer korunur. |
| Fonksiyon | Aynı GUID için farklı varsayılanlar, ardından silme ve değiştirme | Çatışma gösterilir. İki karar ayrı ayrı uygulanır. |
| Fonksiyon | Farklı GUID ile aynı isim, tür veya ad değişikliği | Çakışan yeni isim çıktıyı durdurur. Desteklenmeyen imza değişikliği açıkça listelenir. |
| Alt Blueprint | Aynı kalıtılan ışıkta iki farklı sayısal alan, ardından aynı alan | Bağımsız alanlar birleşir. Ortak alan için seçim gerekir. Üst paket değişmez. |
| Alt Blueprint | Bir tarafta şablonu kaldır, öbüründe alanını değiştir | Eksik şablona ayar kopyalanmaz. |
| Timeline | Süre ve döngüyü farklı dallarda değiştir | Yeniden açılınca iki ayar korunur. PIE içinde süre ve döngüyü gözle. |
| Timeline | Aynı izde yalnız gömülü anahtarı değiştir, diğer dalda süreyi değiştir | Eğri farkı görünür. Yapı farklıyken kısmi uygulama engellenir. |
