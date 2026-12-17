# AI-08 · Data Asset, Material Instance ve Data Table

17 Aralık 2026 · Windows x64 · Unreal Engine 5.8 · BuildId 55116800 · GitBlueprintMerge 0.2.0

[cli_assets08.py](cli_assets08.py) her senaryoyu tamamlanmış bir Merge Lab deposunun ayrı yerel klonunda çalıştırır. Sekiz LFS çatışmasına bir de ilgisiz stage kaydı ekler. Her önizleme ve doğrulama sonrasında hedef dosyanın SHA-256 değerini, tüm index kayıtlarını ve HEAD değerini karşılaştırır. Adayı ayrı bir Unreal sürecinde tekrar açıp özellikleri [regression.py](regression.py) ile denetler.

## Tekrarlama

İlk komutta standart CLI paketini, ikincisinde yalnızca izole deney için derlenmiş CLI paketini kullanın. Her ikisinin yanında UE 5.8 eklentisi bulunmalıdır. Çıktı klasörü mevcut olmalıdır. Varsayılan olarak senaryolar sırayla çalışır.

~~~powershell
python unreal/lab/cli_assets08.py $cli $completedLab $output
python unreal/lab/cli_assets08.py $labCli $completedLab $output --lab-stage
~~~

Her test klonunda `.git/assets08.json` geçen kontrolleri ve CLI özetini içerir. `.git/independent.log` ayrı okumanın kanıtıdır. Bu testlerde commit ve push yapılmaz.

## Sınırlar

Standart DT_Fixture örneğinde Ours, C satırını silerken Theirs düzenliyor. Doldurulmuş seçim planı da bu engeli kaldıramaz. Pozitif Data Table testi için yalnızca geçici klonda ikinci aşamayı Base ile eşitledik. Böylece otomatik satır ekleme ve güncelleme sınanabilir. Bu yapay vaka gerçek bir iki taraflı satır çatışmasında yazma izni anlamına gelmez. Dizi kaydırma ve tüm dizi kararları bu turda kapsam dışındadır.

## Standart CLI sonucu

GitO geliştirme derlemesi `da4705433d463e8145f043694bedebcef23dfc19993a022a6614ca211d333625` ile üç önizleme de üretildi. `validate` aynı SHA-256 değerini verdi. Geçerli özetle `apply --stage` üç hedefte de reddedildi. Çalışma paketi, Git index kayıtları ve HEAD korundu.

| Örnek | Karar | Ayrı okumada doğrulanan değişiklikler |
|---|---|---|
| DA_Fixture | Theirs | 4 alan. LoadFilter ServerOnly, DebugColor R 255 ve G 200 |
| MI_Fixture | Theirs | 6 alan. Roughness 0,2 ve Metallic 1 |
| DT_Fixture | Silme ve düzenleme | 8 değişiklik ve 1 grup. Aday oluşmadı |
| DT_Fixture, Ours = Base | Otomatik | 4 alan. A etiketi, B ve C açıklamaları, E satırı |

## İzole uygulama testi

Yalnızca `TeamPreview=true` ve `AssetStageLab=true` ile hazırlanan test derlemesinde ek türler için yazma yolu açıldı. `GitORelease` bu seçeneği kapatır. Deneydeki CLI SHA-256 değeri `190ac06d39efcdf744d25c6e0e38aa0cd3e487fc65a1a6907f03232b46754dff`.

Data Asset, Material Instance ve sentetik Data Table örneklerinde yanlış aday özeti reddedildi. Doğru özetle yalnızca hedef paket stage edildi. Yeniden açılan alan sayıları sırasıyla 4, 6 ve 4 olarak doğrulandı. Silme ve düzenleme çatışması deneysel derlemede de durduruldu.

Üç örnekte de yedek çalışma dosyasının ilk haliyle, LFS işaretçisi ise onaylı aday özetiyle eşleşti. Diğer yedi çatışmanın aşamaları, ilgisiz kayıt ve HEAD korundu. Standart derlemede 17, deneysel derlemede 20 kontrol geçti.

Son geliştirme paketinde 17 standart kontrol tekrar geçti. Ayrıca Git deposundan `GitORelease=true`, `TeamPreview=true` ve `AssetStageLab=true` birlikte verilerek CLI derlendi. `capabilities` yalnızca Blueprint için stage desteği bildirdi.
