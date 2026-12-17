# AI-09 · UE 5.8 OFPA analizi

17 Aralık 2026 · Windows x64 · BuildId 55116800 · GitOLevelProtocol 1

İzole BuildPlugin derlemesi geçti. MSVC 14.51 için tercih edilen sürüm uyarısı ve motor başlıkları ile SGitBlueprintMergeWindow.cpp içindeki GetViewLocation çağrılarında C4996 uyarıları görüldü. Test DLL SHA-256 değeri `95522F4FC7CAD252F7A52F5300F30B57FE03839671DE72F082713593D9CBEC07`. Kurulu eklenti ve dağıtım paketleri değişmedi.

## Tekrarlama

1. Geçici bir dizinde UE 5.8 için PythonScriptPlugin ve EditorScriptingUtilities etkin, boş bir `LevelTest.uproject` oluşturun. Yanına boş `Content` klasörü ile `AI09.empty` işaret dosyası koyun.
2. [Örnek üreticisini](level09_fixture.py) UnrealEditor-Cmd ile `-run=pythonscript -script=<tam-yol> -unattended -nullrhi` seçeneklerini kullanarak çalıştırın. İlk deneyin ardından bu betik ikinci bir boş projede de iki ışık ve manifest üretti.
3. [CLI kontrolü](cli_level09.py) için proje dizinini fixture olarak verin. Eklentiyi [izole derleme betiğiyle](../build-plugin.ps1) hazırlayın. UAT özel alanları sildiği için ilk derlemede protokol alanını test kopyasına geri ekledik. Betiğin aynı işlemi yapan yeni adımını UAT çıktısının ayrı kopyasında doğruladık.

## Doğrudan commandlet kontrolleri

`-run=GitBlueprintMergeTestCase -LevelMergeCheck -Manifest=<manifest.json> -Report=<rapor.json>` ile seçim göndermeden dört kontrol çalıştırıldı. Her denemede Content, Base, Ours ve Theirs dosyalarının SHA-256 değerleri korundu.

| Senaryo | Çıkış | Sonuç |
|---|---:|---|
| Aynı etiketli iki PointLight | 0 | Twin etiketli iki ayrı GUID bulundu. LightComponent0.Intensity 1000 değerinden Ours tarafında 3000 ve 3001 oldu. LightColor yalnızca Theirs tarafında değişti. |
| Başka ışığın Ours paketi | 2 | Sürümler arası GUID uyuşmazlığı reddedildi. Rapor üretilmedi. |
| Ours eksik | 0 | Varlık çakışması bildirildi. Eksik değerler null olarak korundu. |
| Aynı GUID iki kez | 2 | Yinelenen aktör reddedildi. Rapor üretilmedi. |

Bu kanıt yalnızca okumayı kapsar. Sahne kaydetme, stage ve üretim projesi bağımlılıkları bu teste dahil edilmedi.

## GitO istemcisi

[CLI testi](cli_level09.py) geçici Git index'inde iki haritanın aktörlerini ayırdı. Harici nesneler aktör grubuna girmedi. Protokol işaretini taşımayan eklenti ile analiz reddedildi. Uyumlu eklenti iki Twin aktörünün GUID ve bileşen değerlerini bildirdi. Testten önceki ve sonraki Content özetleri ve Git aşamaları eşleşti. Avalonia Headless testinde aynı oturum altı satır gösterdi. Her aktör için bir varlık satırı ve iki özellik satırı vardı. Sonuç sütunu sahneye değişiklik uygulanmadığını belirtti.
