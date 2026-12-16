# GitO 1.0.1 Team Preview 1

Windows x64 · Unreal Engine 5.8 · GitBlueprintMerge 0.2.0 · BuildId 55116800

Bu paket ekip içi test içindir. İlk denemeyi projenin ayrı bir klonunda ve deneme dalında yapın. Kaydedilmemiş değişiklikleri saklayın. GitO'dan açacağınız proje ve eklentilerin kaynağına güvendiğinizden emin olun.

## Başlarken

1. ZIP'in tamamını kendi bilgisayarınızda kısa, yazılabilir bir klasöre çıkarın. Örneğin `C:\GitO-Test`. Her kullanıcı kendi kopyasını kullanmalı. EXE'yi ZIP içinden çalıştırmayın.
2. Git for Windows ve Git LFS'nin kullanılabildiğini `git --version` ve `git lfs version` ile kontrol edin. Unreal Editor 5.8 ve projeniz için gereken modüller bilgisayarınızda hazır olmalı. Projenin normal şekilde açıldığını ve gerekli LFS nesnelerinin indiğini doğrulayın.
3. `GitO.exe` dosyasını çalıştırın ve test deposunu açın. Kurulum gerekmez. AOT istemcisi ve CLI kendi çalışma zamanlarını içerir. Eklenti yalnızca bu klasörden yüklenir. Projeye veya Engine içine eklenti kopyalamayın.
4. İsteğe bağlı olarak paket klasöründe PowerShell açıp aşağıdaki tanılamayı çalıştırın. `data.ready` doğru olmalı. `missing` eksik LFS içeriklerine karşılık gelen Git blob kimliklerini gösterir.

```powershell
.\gito-cli.exe doctor --repo "D:\ProjeTest" --json
```

## İlk çatışmayı deneme

1. Hedef Blueprint'i kaydedip kapatın. Aynı dosyayı başka bir editörde veya başka bir Git aracında değiştirmeyin. Bu sürüm diskteki dosyayla çalışır.
2. GitO içinde **Local Changes** bölümünde iki tarafın değiştirdiği bir `.uasset` seçin. Sağdaki bölümde aşağı kaydırıp **Merge in Unreal** düğmesine basın. **Take Ours** ve **Take Theirs** dosyanın tamamını seçer.
3. Unreal penceresinde otomatik birleştirilen alanları ve her çatışmayı inceleyin. İlk turda **Cancel** seçin ve çatışmanın açık kaldığını doğrulayın. Yeniden açıp farklı alanlar için iki daldan farklı kararlar verin.
4. **Merge** adayı kaydeder. GitO yeniden açma ve doğrulama sonrasında yalnızca hedef dosyayı stage eder. Commit ve push yapmaz. Hata alırsanız dosyayı elle stage etmeden önce günlükleri inceleyin.
5. GitO'da staged listesini kontrol edin. Unreal açılırken proje ayarlarını da yazabilir. Test projesinde `Config/DefaultInput.ini` oluştu ve stage edilmedi. Beklenmedik dosyalar varsa tek tek inceleyin. Blueprint'i Unreal'da yeniden açın. Compile, bağlantılar, bileşenler, referanslar ve sahnedeki davranışı kontrol edin. PIE çalıştırdıktan sonra sonucu ekibinizle gözden geçirin.

## Yedekler ve geri dönüş

**More → UE Backups** aynı depodaki çalışma kopyalarını ve Base, Ours, Theirs sürümlerini gösterir. Restore önce mevcut dosyayı yedekler ve yalnızca çalışma dosyasını değiştirir. Git index aynı kalır. Önceden stage edilmiş sonuç hâlâ commit edilebilir. Önce staged ve unstaged farklarını ayrı ayrı kontrol edin.

**More → AI Merge** CLI işlemlerini izler. Paneli veya GitO'yu kapatmak bağımsız CLI işlemini durdurmaz. Ajan için [komut kılavuzu](CLI_AGENT.md) bu pakettedir. GitO bir AI modeli çalıştırmaz.

Bir işlem kesildiyse önce Git durumunu, varsa oturum günlüğünü ve yedeği inceleyin. Çalışma klasöründe kalan `.tmp.previous` dosyalarını commit etmeyin. CLI kurtarması eşleşen dosyayı yedek klasöründe saklar. Kesinti sonrası `.git` içinde kullanılmayan özel index kopyaları kalabilir. Standart Git kilitlerini elle silmeyin.

Ayarlar, yedekler ve oturumlar EXE'nin yanındaki `data` altında yerel olarak saklanır. Büyük paketler çok yer tutabilir. Dosyalar otomatik silinmez. Programı kaldırmadan önce gerekli yedekleri saklayın. Başkalarına yalnızca orijinal ZIP'i verin. Kullanılmış klasör proje içeriği ve günlükler barındırır.

## Bu önizlemenin sınırları

- Eklenti tam BuildId eşleşmesi gerektirir. Diğer UE sürümlerinde otomatik birleştirme desteği yoktur.
- Testlerde standart Blueprint, Widget Blueprint, Animation Blueprint, Data Asset, Data Table ve Material Instance örnekleri kullanıldı. Her özel sınıf, eklenti, düğüm veya bağımlılık sınanmadı. Sıfır fark eksiksiz eşitlik garantisi vermez.
- CLI ile stage yalnızca desteklenen üç yönlü Blueprint çatışmalarında açıktır. Haritalar, World Partition dış paketleri, Add/Add ve Modify/Delete otomatik uygulanmaz. UE 5.8 yerleşik dört dosyalı merge penceresi kayıt hatası ve çökme nedeniyle kapalıdır.
- Paket imzasız bir test derlemesidir. ZIP dosyasının SHA-256 değerini yanında verilen değerle karşılaştırın. Ekibinizin yazılım çalıştırma kurallarına uyun.

## Geri bildirim

Hata bildirirken sürümü, UE BuildId'yi, asset türünü, hangi kararı verdiğinizi, beklenen ve gerçekleşen sonucu, Git durumunu ve varsa oturum kimliğini yazın. İlgili log satırlarını paylaşmadan önce dosya yollarını ve proje içeriğini inceleyin. İnceleme için yedeğin tamamını göndermek gerekmez.
