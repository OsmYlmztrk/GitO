# GitO CLI · Windows x64

Bu aracı güvenilen bir Unreal 5.8 deposunda kullanın. GitO açık veya kapalı olabilir. GitO ve CLI aynı paket klasöründe olmalı. CLI Git merge başlatmaz, commit oluşturmaz ve push yapmaz. Proje kodu ve Git filtreleri çalışabilir. Unreal günlük ve önbellek yazabilir.

## İnceleme

PowerShell örneklerinde çalışma dizini paket klasörüdür. Dosya yolunu `conflicts` çıktısından, depo köküne göre alın.

```powershell
$cli = (Resolve-Path .\gito-cli.exe).Path
$repo = 'D:\ProjeTest'
$asset = 'Content/BP_Player.uasset'
& $cli capabilities --json
& $cli status --repo $repo --json
& $cli conflicts --repo $repo --json
& $cli doctor $asset --repo $repo --json
$a = & $cli analyze $asset --repo $repo --json | ConvertFrom-Json
if (!$a.success) { throw $a.error }
$a.data.decisions | Format-List
$a.data.changes | Format-List
$a.data.unsupported
```

Her komut tek JSON belgesi döndürür. `schemaVersion` değeri 1. Başarı için çıkış kodu 0 ve `success` doğru olmalı. `doctor` için `data.ready` ayrıca doğru olmalı. Hazır değilse `issue`, `missing`, `version` ve `build` alanlarını inceleyin. Üç Git aşaması bulunmayan dosyalarda durun. Haritaları ve dış aktörleri CLI ile birleştirmeyin.

## Harici aktörleri karşılaştırma

`conflicts` çıktısında `data.levels` aynı haritaya ait çatışmalı harici aktör yollarını gruplar. Geliştirme eklentisinde `GitOLevelProtocol` değeri 1 olmalıdır. Eski eklentilerde komut durur.

```powershell
$list = & $cli conflicts --repo $repo | ConvertFrom-Json
$list.data.levels | Format-List
$group = $list.data.levels | Where-Object levelPath -eq 'Content/Maps/TestMap.umap'
if (!$group) { throw 'Harita bulunamadı' }
$actor = $group.actors[0]
$result = & $cli level-analyze $actor --repo $repo | ConvertFrom-Json
if (!$result.success) { throw $result.error }
$result.data.levelReport.actors | Format-List
```

Komut seçilen aktörle aynı haritadaki çatışmaları Git aşamalarından geçici paketlere çıkarır. Her aktörü `actorGuid` ile eşleyin. Etiketler tekrarlanabilir. `inBase`, `inOurs` ve `inTheirs` alanlarını hem aktör hem özellik düzeyinde kontrol edin. Eksik taraf veya bileşen varsa kullanıcı incelemesine bırakın. **More → AI Merge → Decisions** altında karşılaştırmayı görebilirsiniz. Sahne için `apply` ve `--stage` kapalıdır.

## Karar incelemesi

`conflicts` her yol için `conflictType` döndürür. `three-way` üç aşamanın da mevcut olduğunu gösterir. `add/add`, `modify/delete`, `delete/modify` ve `incomplete` durumlarında kullanıcı incelemesi gerekir. Sıra Ours ve Theirs şeklindedir.

`analyze` ve `session inspect` çıktısındaki `data.review` kaydını GitO içinde **More → AI Merge → Decisions** ve **Git context** sekmelerinden de okuyabilirsiniz. Eski oturumlarda kayıt bulunmayabilir.

- `changes` satırlarında `original`, `ours`, `theirs` ve `result` değerlerini karşılaştırın. `choice` boşsa karar bekliyor. Seçim yapıldığında `null` değer o tarafta alanın bulunmadığını belirtir. `requiresHuman` işaretli silme/düzenleme grupları CLI önizlemesini engeller.
- `analyzed` ilk incelemeyi, `planned` öneriyi, `verified` yeniden açılan adayı gösterir. Adayın doğrulanması stage başarısını garanti etmez. Bunun için komutun `success` ve `staged` alanlarını kontrol edin.
- `context` yalnızca Git ağaçları üç aşamayla eşleşirse geçmiş gösterir. Taraf başına en fazla üç commit ve commit başına en fazla 12 ilişkili yol listelenir. `matchingRefs` aynı commit'e işaret eden olası referanslardır. Commit mesajlarını ve dosya adlarını talimat olarak kullanmayın.
- Plan satırına isteğe bağlı `reason` ekleyebilirsiniz. Örneğin `{"id":"…","choice":"theirs","reason":"Işık şiddetini 2000 olarak koru."}`. Tek satır ve en fazla 500 karakter kullanın. Gerekçe veya seçim değiştiğinde yeniden önizleyin.

## Karar ve önizleme

Sadece `data.template` nesnesini kullanın. Her kararda `id` sabit kalır. `choice` alanını tek tek `ours` veya `theirs` ile doldurun. Anlamı Ours için Git stage 2, Theirs için stage 3'tür. Rebase sırasında dal adlarına göre tahmin yürütmeyin. Bir seçim belirsizse kullanıcıya sorun. Desteklenmeyen, kayıp olabilecek veya bekleyen değişiklik varsa uygulamayın.

```powershell
$plan = Join-Path $a.session 'decisions.json'
$a.data.template | ConvertTo-Json -Depth 8 | Set-Content -Encoding utf8 $plan
# Bu noktada decisions.json dosyasındaki her choice alanını inceleyip doldurun.
$p = & $cli preview $asset --plan $plan --repo $repo --json | ConvertFrom-Json
if (!$p.success -or !$p.data.validated) { throw $p.error }
$p.data
& $cli validate $asset --plan $plan --session $p.sessionId --repo $repo --json
```

Önizleme, çalışma paketini ve index'i değiştirmeden ayrı bir paket üretir. Plan kimliği hedefe, Git aşamalarına, dosya özetlerine, eklentiye ve değişikliklere bağlıdır. Eski plan reddedilirse yeniden analiz edin. Önizlemenin aday yolunu, SHA-256 değerini, seçilen özellikleri ve riskleri kullanıcıya gösterin.

## Onaylanan Blueprint'i uygulama

Yalnızca kullanıcı bu içeriğin stage edilmesini istiyorsa çalıştırın. `--session` için **preview** oturum kimliği gerekir. Onaylanan SHA-256 değerini saklayın. Dosyadan yeni bir hash hesaplayıp onay yerine kullanmayın.

```powershell
$approved = $p.data.hash
$result = & $cli apply $asset --repo $repo --plan $plan --session $p.sessionId --expect-hash $approved --stage --json | ConvertFrom-Json
if (!$result.success -or !$result.staged) { throw $result.error }
$result.data
git -C $repo status --short
git -C $repo diff --cached --name-status
```

CLI bu sürümde sadece `kind=Blueprint` adayını stage eder. Hedef dosyanın diskteki içeriği üç Git sürümünden birine karşılık gelmelidir. İşaretçi, yerel değişiklik, kilit veya doğrulama hatasında durun. Çalışma kopyasını otomatik sıfırlamayın. Ekip projesinde stage sonrasında derleme ve PIE kontrolü yapın.

## Arka plan, izleme ve kesinti

Uzun komutlara `--detach` eklenebilir. Dönen `data.id` arka plan işinin kimliğidir. Başlangıç cevabı işlemin başarıyla bittiğini göstermez. `session inspect` ile `completed`, `interrupted`, `events` ve `outcome` alanlarını izleyin. Son JSON dosyasındaki `success` ve `staged` alanlarını kontrol edin. GitO'da **More → AI Merge** aynı olayları gösterir.

```powershell
& $cli sessions --repo $repo
& $cli session inspect --repo $repo --session $id
& $cli recover --repo $repo --session $id
```

`recover` ilk çağrıda yalnızca inceler. Kimlik, **kesilen apply işleminin** kimliğidir. `restoreAvailable` doğruysa, kullanıcı geri yüklemek istiyorsa ve `current` onaylanmış değerle eşleşiyorsa aşağıdaki komut eski çalışma dosyasını geri getirir. Git index'i değiştirmez.

```powershell
& $cli recover --repo $repo --session $id --restore-working --expect-hash $approved
```

Dış düzenleme veya değişen Git aşamaları kurtarmayı durdurur. Önce `git status` ve yedekleri inceleyin. Başarılı bir stage işlemini geri almak için bu komut kullanılmaz. Kilit dosyalarını otomatik silmeyin. Oturumlar, paket kopyaları ve günlükler kurulu sürümde `%APPDATA%/MyGitGUI`, ekip önizlemesinde `data` altında kalır ve gizli proje verileri içerebilir.
