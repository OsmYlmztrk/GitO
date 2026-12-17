# GitO Linux x64 deneme paketi

Intel veya AMD x86_64 işlemcili, glibc kullanan bir Linux masaüstü gerekir.
X11 veya XWayland, Git ve sistemde ICU, OpenSSL, fontconfig ile X11 kitaplıkları bulunmalı.
.NET çalışma ortamı pakete dahildir. Git LFS kullanan projeler için git-lfs de kurun.

Arşivin bulunduğu dizinde terminal açın. SHA256 dosyasını da aldıysanız önce
`sha256sum -c GitO-0.2.1-linux-x64.tar.gz.sha256` komutunu çalıştırın.

```sh
tar -xzf GitO-0.2.1-linux-x64.tar.gz
cd GitO
git --version
./gito-cli capabilities
./GitO
```

Klasör içeriğini bir arada tutun. Ayarlar varsayılan olarak ~/.config/GitO altında saklanır.
Bu sürümde otomatik güncelleme ve Unreal Blueprint birleştirme eklentisi yoktur.
Linux masaüstünde açılış henüz doğrulanmadı. Sorun olursa terminal çıktısıyla birlikte
`uname -m` ve `cat /etc/os-release` sonuçlarını paylaşın.

Kaynak koddan paket oluşturmak için depoyu alt modülleriyle indirin. .NET 10 SDK ve Python 3.9+ kurulu bir ortamda depo kökünden aşağıdaki komutları çalıştırın.

~~~sh
git submodule update --init --recursive
python3 package-linux.py
~~~

Arşiv ve SHA256 dosyası artifacts dizinine yazılır.
