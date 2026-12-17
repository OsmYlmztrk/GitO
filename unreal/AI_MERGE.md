# GitO ile AI destekli Unreal çatışma çözümü

17 Aralık 2026 · Tasarım ve kabul planı · [Ana yol haritası](ROADMAP.md) · [Kanban](KANBAN.html) · [Test matrisi](lab/MATRIX.md)

**İlk teslim hedefi:** Harici bir AI ajanı GitO Desktop kapalıyken gerçek bir Blueprint çatışmasını analiz eder, kararlarını uygular, sonucu Unreal'da doğrular ve yalnızca ilgili dosyayı stage eder. Kullanıcı işlem ortasında GitO'yu açtığında önceki kararları ve canlı ilerlemeyi görür. Pencereyi kapatmak işlemi kesmez.

Git işlemlerini ajan kendi araçlarıyla başlatır. GitO, çatışan Unreal paketlerini ve Git index kayıtlarını yönetir. Genel sahne düzenleme ve oyun testleri gerektiğinde mevcut Unreal araçlarına kalır. GitO için ayrı model veya API anahtarı gerekmez.

## Mevcut rotayla ilişki

Fazlar [ana plandaki](ROADMAP.md) işlerle bağlantıyı gösterir. Sürüm numaraları AI özellikleri için yayın taahhüdü değildir. Önce mevcut UE 5.8 kapanış sorunu ve [canlı kabul bulguları](lab/RESULTS.md) takip edilir. AI işleri mevcut dağıtım koşullarını değiştirmez. Durum ve öncelikler Kanban'da tutulur. **AI Merge** filtresi tüm fazları gösterir.

| Faz | Kanban kartları | Teslim koşulu |
| --- | --- | --- |
| 1 · Veri güvenliği | AI-01 | Geçersiz karar ve eksik uygulama güvenle durur. |
| 2 · Test altyapısı | AI-02, AI-03 | GUI olmadan analiz ve kurtarılabilir oturum çalışır. |
| 3 · Blueprint | AI-04, AI-05 | Gerçek üç yönlü çatışma baştan sona çözülür. |
| 4 · Kullanıcı deneyimi | AI-06, AI-07 | Canlı izleme ve gerekçeli inceleme ile ilk teslim tamamlanır. |
| 5 · Kapsam | AI-08–AI-11 | Önce harici actor dosyaları, ayrı bir deneyle tek paketli haritalar değerlendirilir. |
| 6 · Kararlılık | AI-12, AI-13 | Kesinti, ölçek, paketleme ve ajan entegrasyonu doğrulanır. |

## Çalışma modeli

CLI ve Desktop aynı C# çekirdeğini kullanır. Kısa sorgular doğrudan çalışır. Uzun işler için yalnızca oturum süresince yaşayan bağımsız bir süreç (worker) kullanılır. Sürekli servis gerektirmez. İşlemin sahibi worker'dır. GUI kapalıyken de işleyiş aynıdır.

Her oturum çalışma ağacına (worktree) bağlı bir kimlik, kalıcı durum ve sıra numaralı olay günlüğü taşır. GUI son durumu okur, eksik olayları sırayla tamamlar ve yeni olayları izler. Bildirim kaçırılırsa günlüğe başvurur. İlk sürümde GUI gözlemcidir. Sonraki sürümde kullanıcı kararları da aynı süreç üzerinden uygulanır.

### Faz 1 · Güvenlik

**AI-01 — Kararları doğrula.** Planı Git çatışma kayıtlarına, giriş hash'lerine, hedef dosyaya, eklenti ve protokol sürümüne bağla. Her kararı kararlı bir kimlikle eşle. [Commandlet](GitBlueprintMerge/Source/GitBlueprintMerge/Private/GitBlueprintMergeCommandlet.cpp) sıra numarası beklediği için eşlemeyi yalnızca doğrulanmış analiz üzerinden yap. Hatalı, yinelenen, fazladan veya eksik seçimde uygulamayı durdur. Desteklenmeyen değişikliği ve bekleyen kararı açıkça raporla. Kapsam dışı veri içeren bir pakette sıfır fark tek başına eşitlik kanıtı değildir.

### Faz 2 · Bağımsız çalışma

**AI-02 — Core ve CLI.** [UnrealMerge](../src/ViewModels/UnrealMerge.cs) içindeki analiz, doğrulama ve stage işlemlerini pencere, onay diyaloğu ve UI thread bağımlılıklarından ayır. CLI yetenekleri, motor ve eklenti uyumunu, LFS durumunu ve çatışmaları sürümlü JSON olarak döndürsün. Tanılama mesajları JSON çıktısına karışmasın.

**AI-03 — Oturum ve kurtarma.** Aynı çalışma ağacında tek GitO yazıcısına izin ver. Başka Git araçları bu kilidi paylaşmayacağından yazma ve stage öncesinde girdileri yeniden kontrol et. İlk yazımdan önce özgün dosyaları ve ilgili index kayıtlarını sakla. Her adımı kaydet. Kesintiden sonra dış değişiklik varsa dur. Yoksa tamamlanmış adımları tekrarlamadan devam et veya yalnızca oturumun etkilerini geri al. Mevcut elle yedek geri yükleme davranışını koru.

### Faz 3 · İlk çalışan akış

**AI-04 — Blueprint karar planı.** Base, Ours ve Theirs sürümlerinden otomatik birleşen değişiklikleri, karar gruplarını ve desteklenmeyen alanları çıkar. Önce özet, istek üzerine ayrıntı ver. Tekil ve toplu kararları kabul et. İlk aşamada yalnızca eklentinin desteklediği taraf seçimlerini uygula. Ertelenen çatışma açık kalır.

**AI-05 — Adayı doğrula ve uygula.** Önizleme çalışma dosyasını ve index'i değiştirmez. Adayı ayrı Unreal sürecinde yeniden aç, Blueprint'i derle, kararların ve korunması gereken bağımsız değerlerin sonucunu karşılaştır. Başarısız kapanış, değişmiş hash veya eksik değer stage işlemini durdurur. Gerçek LFS deposunda ilgisiz staged dosyaların aynen kaldığını doğrula. Otomatik commit oluşturma.

### Bugün çalışan CLI

Team Preview 1 ile [CLI](../cli/Program.cs) ve Desktop motor bulma, rapor, yedek, paket ve [stage](../src/Models/UnrealGitTransaction.cs) kontrollerini paylaşır. Kalıcı oturumlar, arka plan işlemleri, salt okunur izleme ve Blueprint için açık onaylı uygulama vardır. [Ajan kılavuzu](CLI_AGENT.md) gerçek komutları ve kurtarmayı açıklar. CLI yalnızca güvenilen proje ve eklentilerle çalıştırılmalı. Unreal proje kodu ve Git filtreleri çalışır, önbellek ve günlükler yazılabilir.

Proje kökünde `dotnet build cli -c Release` çalıştır. Windows'ta `cli/bin/Release/net10.0/gito-cli.exe` için .NET 10 gerekir. Çalışma dizini yerine `--repo`, kurulu sürüm yerine `--plugin <GitBlueprintMerge.uplugin>` verilebilir. UE 5.8 ile sınanan aday 0.2.0, rapor protokolü 2. Standart çıktıda tek JSON belgesi döner. `schemaVersion` 1, çıkış kodu başarıda 0, hatada 1. Tanılamada ayrıca `data.ready` alanına bak. `missing` yerelde bulunamayan LFS içeriklerinin Git blob kimliklerini verir.

```sh
gito-cli capabilities --json
gito-cli doctor --json
gito-cli status --json
gito-cli conflicts --json
gito-cli analyze Content/BP_Player.uasset --json
gito-cli preview Content/BP_Player.uasset --plan decisions.json --json
```

Analizden yalnızca `data.template` nesnesini decisions.json olarak kaydet. Her `choice` alanına `ours` veya `theirs` yaz. Kararları `data.decisions` içindeki kimlik ve özelliklerle eşle. Önizleme yeniden analiz eder, karar raporunu karşılaştırır ve adayı ayrı Unreal sürecinde doğrular. Desteklenmeyen değişiklik varsa durur. `session` geçici klasör yoludur. Paketler ve günlükler inceleme için orada kalır. Çalışma paketi ve Git index'i değişmez. [Canlı örnek](lab/cli_smoke.py) sekiz çatışmalı test deposunu kullanır.

### Oturum komutları

Önizleme kimliğini PREVIEW_ID, onaylanan özeti SHA256 yerine yazın. Arka planda başlatılan işi JOB_ID ile takip edin.

```sh
gito-cli validate Content/BP_Player.uasset --plan decisions.json --session PREVIEW_ID --json
gito-cli apply Content/BP_Player.uasset --plan decisions.json --session PREVIEW_ID --expect-hash SHA256 --stage --json
gito-cli sessions --json
gito-cli session inspect --session JOB_ID --json
```

### Faz 4 · Görünürlük ve karar bağlamı

**AI-06 — Canlı izleme.** Panelde dosya, aşama, otomatik ve AI karar sayıları, bekleyen işler, hata ve yedek konumu görünür. Analiz sırasında GUI'yi aç, kapat ve yeniden aç. Olaylar kaybolmadan veya çoğalmadan aynı sonuca ulaşılmalı.

**AI-07 — Karar inceleme.** Salt okunur aşama tamamlandı. CLI ve More → AI Merge ortak kayıttan Base/Ours/Theirs/Result değerlerini, gerekçeyi ve Git geçmişini gösterir. Silme/düzenleme çakışması varsa CLI kullanıcı incelemesi ister. [Kullanım ve sınırlar](CLI_AGENT.md)

**Sonraki etkileşimli aşama.** Güvenli duraklatma, iptal ve kullanıcı müdahalesi ekle. Eski ekranın yeni kararı ezmesini oturum sürümüyle önle.

### Faz 5 · Sahne ve asset kapsamı

**AI-08 — Destek matrisi.** [Beş ek paket türünün testleri](lab/MATRIX.md) tamamlandı. Widget Blueprint, Animation Blueprint, Data Asset, Data Table ve Material Instance için okuma, uygulama ve doğrulamayı ayrı kaydet. Add/Add ve Modify/Delete gibi eksik sürümlü durumları sınıflandır. Test edilmemiş işlemleri otomatik uygulamaya açma.

**AI-09 — One File Per Actor (OFPA) analizi.** [Salt okunur analiz](lab/level09.md) doğrulandı. Harici actor dosyalarını level'a göre grupla. [LevelMerge](GitBlueprintMerge/Source/GitBlueprintMerge/Private/LevelMerge.cpp) sonuç raporunu actor GUID, bileşen, property, üç sürümün değerleri ve varlık durumuyla genişlet. GitO istemcisini bu rapora bağla. Aynı adlı actor'ları karıştırma.

**AI-10 — İzole sahne birleştirme.** [İki ışık deneyi](lab/light10.md) geçti. Genel uygulama kapalı. Aynı Unreal paket yollarını koruyan bir kopyada çalış. Canlı sahnedeki kaydedilmemiş düzenlemeleri koru. Hedef bulunamazsa veya değer aktarılamazsa dur. Aynı ışığın bir tarafta rengi, diğer tarafta yoğunluğu değiştiğinde yeniden açılan sahnede ikisi de korunmalı. Bileşen eksikse hiçbir ilgili paket stage edilmemeli. Silme ve düzenleme çakışmasını ilk sürümde ertele.

**AI-11 — Tek dosyalı `.umap` fizibilitesi.** Üç world'ü izole yüklemeyi, actor kimliklerini, attachment ilişkilerini, Level Blueprint ve referans bütünlüğünü sınayarak destek sınırını belgele. Güvenilir sonuç elde edilene kadar mevcut Unreal penceresine yönlendir. OFPA teslimini bu deneye bağlama.

### Faz 6 · Yayına hazırlık

**AI-12 — Kesinti ve ölçek testleri.** Aday doğrulandıktan sonra ve ilk paket yazılıp index güncellenmeden önce worker'ı ayrı ayrı sonlandır. Yeniden açılışta devam ve geri alma yollarını test et. Kilitli index, disk hatası, eşzamanlı Git işlemi, başka ajan ve Unreal çökmesini dene. Büyük sahne ve çoklu asset kuyruğunda süreyi ölç. CLI, worker ve eklenti kimliklerini CI ve AOT kabul kayıtlarına bağla.

**AI-13 — Ajan kılavuzu ve isteğe bağlı MCP.** CLI ile keşif, karar planı, hata kodları ve kurtarma örneklerini içeren bir skill hazırla. MCP aynı çekirdeği ve yetenek listesini kullansın. Yeni bir ajan önceki oturumun kararlarını okuyup eksik adımdan devam edebilmeli.
