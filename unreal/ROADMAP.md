# GitO Unreal merge yol haritası

## 17 Aralık 2026 · Karar incelemesi

[GitO 0.2.1 paket testi](lab/UE58-021.md) geçti. AI-07 ayrı geliştirme derlemesinde doğrulandı. [AI-08 paket testleri](lab/MATRIX.md) ve [AI-09 salt okunur analizi](lab/level09.md) tamamlandı. [AI-10](lab/light10.md) izole kopyalarda sınanıyor.

## GitO 0.2.0 · Windows x64

Kurulum paketi ve CLI, önizlemede doğrulanan UE 5.8 eklentisini ve merge kontrollerini kullanır. Yerleşik dört dosyalı merge ve OFPA kapalıdır. Projeye özgü bağımlılık testleri devam ediyor. 1.0.1-preview.1 ayrı bir dahili test paketidir.

## 16 Aralık 2026 · Ekip önizlemesi

[GitO 1.0.1 Team Preview 1](TEAM_PREVIEW.md) · [CLI ve kurtarma](CLI_AGENT.md) · [Kanıtlar](lab/RESULTS.md). Windows x64 ve UE 5.8 için ayrı taşınabilir paket. Mevcut genel sürüm, prebuilt ve kurulu eklenti değişmedi. Yerleşik dört dosyalı merge önizlemede kapalı. Gerçek proje bağımlılıkları ve genel dağıtım kabulü açık.

[Kanban panosunu aç](KANBAN.html) · 17 Aralık 2026 başlangıç görünümü. Kart değişiklikleri tarayıcıda saklanır.

15 Aralık 2026 • Sürüm numaraları hedeftir. İşaretli maddeler GitO kaynak kodunda uygulanmıştır. Yayın için gerçek UE testi gerekir.

## AI ile çatışma çözümü

[AI Merge yol haritası](AI_MERGE.md) aynı altı fazı izler. [Kanban](KANBAN.html) üzerinde **AI Merge** filtresiyle ilgili kartları birlikte görebilirsin. Faz 1–2 güvenlik ve test altyapısını, Faz 3–4 ilk uçtan uca Blueprint çözümünü ve canlı izlemeyi, Faz 5–6 sahne desteğini ve kurtarma testlerini kapsar. Mevcut sürüm ve canlı kabul hedefleri korunur.

## Faz 1 — v0.2.0 • Veri güvenliği

- [x] Etkileşimli Unreal süreci hatayla kapandığında yazılı rapor olsa da stage işlemini durdur. Adayı ve logları yedek klasöründe koru.
- [x] Karar sonucunu ayrı Unreal sürecinde yeniden aç. Protokol 2 ile Blueprint derle ve adını doğrula. Sonucun SHA-256 özeti değiştiyse kaydetme.
- [x] Eski raporlarda tek değer olarak işlenen çakışmalı Data Asset koleksiyonlarını durdur. Yeni eklenti kodunda tüm diziyi değiştiren seçimi işaretle.
- [x] [Canlı demo bulgularını](lab/RESULTS.md) yeni C++ derlemesi ve yeni GitO ile tekrar değerlendir. 0.2.0 adayında karma seçim, Cancel ve X kapatma geçti.
- [x] Okunabilir çalışma kopyası bulunan çatışmalı Unreal paketlerinde yanlış çözüldü bildirimini önle. AOT üzerinden LFS stage sonucunu kontrol et.

- [x] Git komutunun sonucunu kontrol et. Başarısız stage sonrasında başarı bildirme.
- [x] Çalışma dosyasını yedekle ve SHA-256 ile dış değişiklikleri denetle.
- [x] Eklenti sonucunu aynı diskte atomik olarak değiştir. Stage hatasında başka düzenleme yoksa yedeği geri yükle.
- [x] Eksik, kısa, LFS pointer veya hatalı paket imzalı girdileri ve çıktıları reddet.
- [x] Analiz çıktısını karar çıktısından ayır. Hatalı yazım raporunu reddet.
- [x] İptalde etkileşimli editörü zorla kapatma. Kayıt aşamasında iptali kilitle.
- [x] Yerleşik Unreal -diff için ayrı boş çıktı hazırla. Sıfır çıkış, paket başlığı, SHA-256, GitO onayı ve değişmemiş index koşullarında uygula.
- [x] Yerleşik UE 5.8 iptalini ve hatalı kayıtlarını sınadık. Sıfır çıkış kodunda bile günlükte kayıt hatası varsa sonucu engelle.
- [ ] Yerleşik araç temiz çıktı verdiğinde GitO onay ve ret akışını canlı doğrula. [UE 5.8 engeli](lab/RESULTS.md).
- [x] Git index çatışma kayıtlarını okuma, kayıt ve stage öncesinde karşılaştır. Bu kontroller eşzamanlı Git işlemlerini kilitlemez.
- [x] Sentetik paketlerle kilitli index, geri alma, dış değişiklik ve geçersiz çıktı senaryolarını test et. Proje kökünde `dotnet run --project tests/UnrealMergeRegression -c Release` çalıştır.
- [x] Gerçek UE paketleriyle LFS, iptal, kilitli index, salt okunur hedef ve bozuk paketleri sına. Kısmi yazma sonrası disk doluluğunu simüle et.
- [x] AI-01 için girdilere bağlı karar planı, değişen grup numaraları ve geçersiz seçimleri doğrula.
- [x] More → UE Backups ekranı. Her oturumun orijinali ve Base/Ours/Theirs sürümleri elle silinene kadar UnrealBackups altında kalır. Geri yükleme yeni yedek alır ve Git index kaydına dokunmaz. Eski, oturum bilgisi olmayan yedekler klasörde kalır.

## Faz 2 — v0.3.0 • Kaynak ve test altyapısı

- [x] AI-02 için [bağımsız CLI](AI_MERGE.md) ile JSON tanılama, analiz ve geçici önizleme.
- [x] AI-02 ortak kayıt ve stage işlemini GUI'den ayır. AI-03 kalıcı oturum, sıralı olaylar, bağımsız işçi ve güvenli geri yüklemeyi sına.
- [x] AI-04 ve AI-05 ile Blueprint planını önizle. Ayrı süreçte 19 değişikliği denetle ve yalnızca onaylanan SHA-256 değerindeki adayı stage et.
- [x] AI-06 için More → AI Merge ile çalışan ve tamamlanan işlemleri göster. GitO kapatılıp açıldığında olayları yeniden oku.
- [x] AI-07 salt okunur karar incelemesi. More → AI Merge altında Git geçmişi, dört değer, gerekçe ve doğrulanmış aday özeti gösteriliyor. Silme/düzenleme uyuşmazlığı insan incelemesine ayrılıyor. [Testler](lab/RESULTS.md)
- [x] AI-08 [destek matrisi](lab/MATRIX.md). Beş ek paket türünde önizleme, yeniden açma, onay ve ret kontrolleri çalıştırıldı.
- [x] AI-09 harici aktörleri seviyeye göre grupla. GUID, bileşen, alan, varlık ve üç sürüm değerlerini CLI ve masaüstünde göster.
- [ ] AI-10 izole sahne birleştirmesi. İki ışık, eksik bileşen ve UnrealEditor-Cmd içinde kaydedilmemiş değişiklik deneyleri geçti. Etkileşimli editör, GitO içinden aday üretimi, çoklu paket geri alma ve açık onayla stage kabulü bekliyor.
- [ ] Etkileşimli karar değişiklikleri için oturum sürümü, güvenli duraklatma ve iptal ekle.

- [x] MyNewGitGUI kaynaklarını al ve izole derleme betiği oluştur. Betik kurulu eklentiyi ve dağıtım klasörünü değiştirmez.
- [x] Kaynak sürümü 0.2.0 için ayrı derleme al. [BuildId, protokol 2, DLL özeti ve iki yönlü dizi testi](lab/RESULTS.md) kaydedildi.
- [ ] Etkileşimli kapanış ve tam kabul turu sonrasında doğrulanmış adayı dağıtım paketine al.
- [x] [Destek matrisi ve kabul listesi](lab/MATRIX.md), izole istemci hazırlığı ve yeni Git LFS depolarında sekiz senaryoyu çalıştıracak regresyon kodu hazır.
- [x] Paket kimliği, protokol 2, yeniden açma, Blueprint derleme, alan ve referans karşılaştırması için otomatik kontroller ve JSON/Markdown rapor üretimi eklendi.
- [ ] Son turda derleme ve regresyonları çalıştır. Paketli DLL ile canlı kapanış, gerçek bağımlılıkların yüklenmesi, geri yükleme ve AOT sonuçlarını raporla.

- [x] [Sürüm kanıtı denetimi](lab/acceptance.py) ile tek çalıştırmanın 26 otomatik senaryosunu ve dokuz canlı kabul kaydını istemci ve DLL kimliklerine bağla. Çalıştırma son turda.

## Faz 3 — v0.4.0 • Blueprint birleştirme

- [x] Kaynak koda fonksiyon yerelleri, kalıtılan bileşen ayarları ve Timeline için karşılaştırma ve desteklenmeyen değişiklik bildirimi eklendi. Derleme ve canlı doğrulama bekliyor.
- [x] Fonksiyon imzası değiştiğinde mevcut yerel listeyi koruyan, GUID ile ekleme, silme ve varsayılan değer kararlarını uygulayan kod yazıldı.
- [x] Eşleşen kalıtılmış bileşen ve Timeline şablonlarında düzenlenebilir sayısal alanlar, enum ve bool ayarları için tekil uygulama ve derleme sonrası değer karşılaştırması eklendi.
- [ ] Yerel değişken ad ve tür değişimlerinde referansları güncelle. Şablon ekleme ve silme, karmaşık bileşen alanları, Timeline izleri ve eğri anahtarları için uygulama desteğini genişlet. Bu değişiklikler şimdilik otomatik uygulanmıyor.
- [ ] [Faz 3 canlı senaryolarını](lab/MATRIX.md) gerçek demoda uygula. Önceki 26 otomatik senaryonun kapsamı bu yeni işlemleri doğrulamıyor.
- [ ] Node, pin, bağlantı, değişken, varsayılan değer, fonksiyon, makro, Event Graph, bileşen ağacı, yeniden adlandırma ve silme sonrası referans bütünlüğünü test et. Eksikleri tamamla.

## Faz 4 — v0.5.0 • Kullanıcı deneyimi

- [ ] Base, Ours, Theirs ve Result görünümü, canlı önizleme, renkler ve çatışmaya odaklanma.
- [ ] Tekil veya toplu uygulama, geri alma, yineleme, geçmiş ve ayrıntılı hata raporları. Eklenti kurulumunu, sürüm sorunlarını ve LFS depo ayarlarını arayüzde açıkla.

## Faz 5 — v0.6.0 • Kapsam

- [ ] Birden fazla UE sürümü ve temiz kurulum testleri. Widget Blueprint, Animation Blueprint, Data Asset, Data Table ve Material Instance desteğini doğrula. Material Graph, Level ve World Partition için fizibilite çalış.
- [ ] Add/Add ve Modify/Delete için uygun karar akışları tasarla.

## Faz 6 — v1.0 • Kararlılık ve performans

- [ ] Açık editör oturumunu kullan, yeniden başlatmaları azalt, büyük Blueprint performansını ölç.
- [ ] Çoklu asset kuyruğu, çökme kurtarma, CI/CD paketleme, geliştirici ve kullanıcı kılavuzları.

## Önceki plan

MyNewGitGUI projesindeki docs/todo.md, docs/unreal-merge.md ve docs/unreal-guide.md kaynak alınmıştır. Oradaki Phase 1 eklenti içi kayıp tespitidir. Bu plandaki Faz 1 GitO dosya ve Git işlemlerini kapsar.
