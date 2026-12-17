# AI-08 · Widget ve Animation Blueprint

17 Aralık 2026 · Windows x64 · Unreal 5.8 · Eklenti 0.2.0

[CLI testi](cli_blueprints08.py) tamamlanmış TeamPreview16 laboratuvarından iki ayrı yerel klon oluşturdu. Her klonda sekiz LFS çatışması ve önceden stage edilmiş ilgisiz bir dosya vardı. İstemci AI-07 taşınabilir geliştirme derlemesinin izole kopyasıydı. CLI SHA-256 değeri `da4705433d463e8145f043694bedebcef23dfc19993a022a6614ca211d333625`.

| Örnek | Otomatik değişiklik | Yeniden açılan adaydaki alanlar |
|---|---:|---|
| WBP_Fixture | 5 | PlayButton türü UMG Button, başlık Theirs title, açıklama Theirs description, Score türü Integer ve başlangıç değeri 0 |
| ABP_Fixture | 4 | bAlwaysUpdateSourcePose açık, bUseMultiThreadedAnimationUpdate kapalı, Speed türü Float ve başlangıç değeri 0 |

Her iki örnekte de manuel karar sayısı sıfırdı. Protokol 2 ikisini de `Blueprint` olarak raporluyor. Alt türler bu testte laboratuvarın oluşturduğu bilinen örneklerden belirlendi. Test, başka projelerdeki tüm alt türlere veya çözümsüz karar gruplarına genellenemez.

## Uygulama sonucu

Her iki klonda analiz, önizleme ve ayrı doğrulama geçti. Yanlış SHA-256 ile uygulama reddedildi. Bu aşamalarda hedef ve index değişmedi. Onaylı özetle uygulandığında yeniden açılan alanlar eşleşti. Yedek orijinal baytları korudu. Çalışma paketi ve stage edilen LFS işaretçisi onaylı adayla eşleşti. Diğer yedi çatışma, ilgisiz index kaydı ve HEAD değişmedi.

| Yerel klon | Aday SHA-256 | Uygulama oturumu |
|---|---|---|
| ABP c4sii9bn | `752707EEF6C78A3F12F0ABCD655BDCC6CB7BEA99F489FA64AE5D2F9CF2C74B39` | `9555bcaaca3241d39fea84eec738b5ee` |
| WBP 6uetm864 | `7A7B250613688A6CBFEB67393281849A71DA2AD56129F640AD4BA501E86A25A6` | `afe273b0c2e54520a35e43987c107389` |

## Tekrar çalıştırma

Taşınabilir CLI, tamamlanmış laboratuvar ve yeni klonların saklanacağı mevcut klasör yollarını verin. Her çalıştırma sonucunu oluşturduğu klonun `.git/blueprint08.json` dosyasına kaydeder.

```powershell
python cli_blueprints08.py $cli $run $output WBP
python cli_blueprints08.py $cli $run $output ABP
```

Her iki senaryo son geliştirme paketindeki CLI ve GitOLevelProtocol 1 eklentisi ile ayrı klonlarda tekrar çalıştırıldı. On kontrolün tamamı geçti.
