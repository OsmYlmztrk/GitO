# AI-10 · İki ışıkla izole OFPA deneyi

17 Aralık 2026 · UE 5.8 · Yerel çalışma klasörü `Light10-zxz1xi70`

[Deney betiği](isolated_light10.py) AI-09 analizinden gelen `sameLabel-report.json` dosyasını kullandı. [Unreal Python betiği](isolated_light10_worker.py) dört ayrı süreçte çalıştı. Her kopyada harita yolu `/Game/Maps/TestMap` olarak kaldı.

1. Theirs kopyasındaki iki Twin ışığı GUID ile bulundu. Gerçek LightColor değerleri raporla eşleşti.
2. Ours kopyasında ikinci hedefe bulunmayan bileşen adı verildi. Tüm hedefler düzenlemeden önce kontrol edildiği için hiçbir paket değişmedi.
3. Başka bir Ours kopyasında iki ışığın yoğunluğu korunarak Theirs renkleri aktarıldı. Sadece iki harici aktör paketi değişti.
4. Yeni Unreal işleminde kayıtlar yeniden açıldı. Sonuçlar aşağıdaki değerlerle eşleşti.

| Aktör GUID | Intensity | LightColor RGBA |
|---|---:|---|
| d364a705-4991-646d-4877-428c0f427444 | 3001 | 255, 124, 89, 0 |
| 9cd67477-4072-5351-dbc0-de93f8f59250 | 3000 | 255, 124, 89, 0 |

İlk kayıt denemesinde `save_current_level` haritayı da değiştirdi. SHA-256 karşılaştırması bu adayı reddetti. Başarılı turda yalnızca harici aktör paketleri kaydedildi. Kaynak Content, Base, Ours ve Theirs dosyalarının özetleri korundu.

## Kaydedilmemiş düzenleme deneyi

İkinci turda `Light10-0a08w0as` klasöründe GitO CLI tarafından üretilen `level.json` kullanıldı. Beşinci süreçte UnrealEditor-Cmd haritayı açtı ve bir ışığın yoğunluğunu 9876 yaparak kaydetmeden bekledi. İzole aday diskteki Ours kopyasından üretildi. Yeniden açıldığında adayın yoğunlukları 3001 ve 3000 olarak kaldı. Bekleyen süreçte hem 9876 değeri hem kaydedilmemiş paket listesi korundu. Kaynak dosyaların SHA-256 değerleri değişmedi.

Bu deney Git index'ini kullanmaz. Etkileşimli editörde kabul, GitO içinden sahne adayı üretme, çok paketli geri alma ve stage açık işlerdir.

```powershell
python isolated_light10.py $UnrealEditorCmd $AI09Fixture $OutputFolder --report-file $LevelJson --live
```

## Uçtan uca tekrar

Ayrı üretilen ikinci TestMap örneğinde [CLI betiği](cli_level09.py) yeni bir geçici Git deposunda iki harita grubu oluşturdu. Eklentiyi paket klasöründen bulan CLI, iki yeni GUID için analiz raporu üretti. `Light10-fn49ygke` çalıştırmasında bu raporla eksik bileşen, izole kayıt, yeniden açma ve eşzamanlı kaydedilmemiş düzenleme kontrolleri geçti. Testin başında ve sonunda Git index kayıtları ve kaynak Content dosyalarının özetleri eşleşti. İzole adaylar stage edilmedi.

```powershell
python cli_level09.py $cli $AI09Fixture $OutputFolder --live-editor $UnrealEditorCmd
```
