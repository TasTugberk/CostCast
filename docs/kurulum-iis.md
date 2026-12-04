# CostCast'i IIS'e kurma (sertifika dahil)

Bu belge CostCast'i kurumun Windows sunucusundaki IIS'e kurmayı, güncellemeyi ve HTTPS sertifikası bağlamayı adım adım anlatır. Sunucuda internet gerekmez; her şey tek bir kurulum paketiyle gelir.

**Kısaca kurulum:**
1. Sunucuya gerekenleri bir kez kurun ([Bölüm 1](#1-sunucu-hazırlığı-bir-kez)).
2. Paketi alın ([Bölüm 2](#2-kurulum-paketini-alma)).
3. `deploy-iis.ps1`'i iki kez çalıştırın. İlkinde ayar dosyası oluşur; doldurduktan sonraki çalıştırmada site kurulur ([Bölüm 3](#3-ilk-kurulum)).
4. Sertifika varsa HTTPS'i açın ([Bölüm 4](#4-https-ve-sertifika)).

---

## 1. Sunucu hazırlığı (bir kez)

| Ne | Nasıl |
|---|---|
| **Windows Server ve IIS** | Yönetici PowerShell'de: `Install-WindowsFeature Web-Server, Web-Windows-Auth, Web-AppInit`. Web-Windows-Auth "Windows ile giriş" içindir. Web-AppInit, sitenin IIS ile birlikte başlamasını sağlar; toplantı notlarını Azure DevOps'a yayımlayan arka plan işi bunu gerektirir. |
| **ASP.NET Core 10 Hosting Bundle** | İnternet erişimi olan bir bilgisayarda Microsoft'un .NET 10 indirme sayfasından *Hosting Bundle* çevrimdışı kurulum dosyasını (`dotnet-hosting-10.x.x-win.exe`) indirin. Sunucuya kopyalayıp kurun, ardından `iisreset` çalıştırın. **Bu dosya IIS'ten sonra kurulmalıdır.** |
| **PostgreSQL** (16 veya üzeri) | Aynı sunucuda ya da ayrı bir veritabanı sunucusunda. `costcast` adında bir veritabanı ve onun sahibi olan bir kullanıcı oluşturun. |
| **Güvenlik duvarı** | Sunucuya 80 (HTTP) ve 443 (HTTPS) portlarından erişilebilmeli. IIS kurulumu bu kuralları genellikle kendisi ekler. CostCast sunucusu da şunlara ulaşabilmeli:<br>• PostgreSQL'e (5432)<br>• etki alanı denetleyicisine (LDAP, 389; LDAPS seçilirse 636)<br>• kullanılacaksa Azure DevOps Server'a (443) |
| **DNS kaydı** (önerilir) | `costcast.kurum.local` gibi bir adın sunucunun IP'sini göstermesi. HTTPS kullanacaksanız gereklidir: sertifika bu ada verilir. |

Kontrol için IIS Yöneticisi'nde **Modüller** listesinde `AspNetCoreModuleV2` ve `WindowsAuthenticationModule` görünmeli.

---

## 2. Kurulum paketini alma

Paket, kaynak koddan bir derleme bilgisayarında üretilir. O bilgisayarda .NET 10 SDK, Node.js 22 ve NuGet/npm paketlerine erişim (internet ya da kurumun iç paket deposu) olmalıdır.

```powershell
./scripts/build-release.ps1
```

Komut tüm testleri çalıştırır ve `out\CostCast-<tarih>-<sürüm>.zip` dosyasını üretir (yaklaşık 60 MB). Azure DevOps Server'da derleme hattı (pipeline) kurulduysa aynı zip, `main` dalının her derlemesinde **CostCast** adlı çıktı olarak oluşur.

| Paketin içinde | Ne işe yarar |
|---|---|
| `app\` | Sitenin kendisi |
| `migrate\efbundle.exe` | Veritabanı tablolarını oluşturur ve günceller (sunucuda .NET SDK gerekmez) |
| `deploy-iis.ps1` | Kurulum ve güncelleme betiği |
| `appsettings.Production.template.json` | Sunucu ayarları şablonu |
| `version.txt` | Sürüm bilgisi |

---

## 3. İlk kurulum

### 3.1 Betiği ilk kez çalıştırın

Zip'i sunucuya kopyalayıp bir klasöre açın. O klasörde PowerShell'i **"Yönetici olarak çalıştır"** ile açın:

```powershell
.\deploy-iis.ps1                                    # site 80 portunda
.\deploy-iis.ps1 -HostName costcast.kurum.local     # site kendi adıyla (HTTPS için önerilir)
```

İlk çalıştırmada betik klasörleri ve `C:\CostCast\app\appsettings.Production.json` dosyasını oluşturur, sonra **durur**: önce bu dosyanın doldurulması gerekir.

### 3.2 Ayar dosyasını doldurun

Dosyada veritabanı parolası olduğu için betik onu yalnızca **Yöneticiler**, **SYSTEM**, betiği çalıştıran kişi ve **CostCast uygulama havuzu** okuyabilecek şekilde kilitler. Bu yüzden Not Defteri'ni **yönetici olarak** açıp dosyayı öyle düzenleyin. `CHANGE_ME` yazan her yeri doldurun.

| Ayar | Ne yazılır |
|---|---|
| `ConnectionStrings:CostCast` | PostgreSQL bağlantısı, ör. `Host=db01.kurum.local;Port=5432;Database=costcast;Username=costcast;Password=…` |
| `Directory:Domain` | Kısa etki alanı adı, ör. `KURUM` |
| `Directory:DnsDomain` | Uzun etki alanı adı, ör. `kurum.local` |
| `Directory:Server` / `Port` / `UseSsl` | LDAP sunucusu, ör. `kurum.local` (herhangi bir etki alanı denetleyicisi) ya da `dc01.kurum.local`; `389`, `false`. Bu varsayılan bağlantı Kerberos ile imzalanır ve şifrelenir: parola ağda gitmez, sertifika gerekmez. LDAPS için `636`, `true` (etki alanı denetleyicisinde sertifika gerekir). Şifresiz LDAP hiç kullanılmaz. |
| `Directory:BaseDn` | ör. `DC=kurum,DC=local` |
| `Directory:BootstrapAdmins` | İlk yönetici hesap(lar)ı, ör. `["KURUM\\ali.veli"]`. Bu kişi CostCast'e ilk girişinde otomatik yönetici olur, sonra diğer kullanıcıları ve rollerini **Kullanıcılar** sayfasından ekler. Varsayılan bir yönetici hesabı ya da parolası **yoktur**. |
| `AzureDevOps` | Hazır olana kadar `"Enabled": false` bırakın ([Bölüm 7](#7-azure-devops-bağlantısı)). |
| `DataProtection` ve `Logs` | Betik doldurur; değiştirmeyin. |

**`Directory` değerlerini bulmak için:** paketteki `check-directory.ps1` betiğini sunucuda, bir etki alanı hesabıyla açılmış PowerShell'de çalıştırın (yönetici gerekmez, parola sormaz, hiçbir şeyi değiştirmez):

```powershell
.\check-directory.ps1
```

Betik:
- etki alanını ve etki alanı denetleyicisini bulur;
- 389 ve 636 portlarına bakar;
- CostCast'in yaptığı gibi 389 üzerinden Kerberos şifrelemesiyle bağlanır ve sizin adınızı ve e-postanızı dizinden okur;
- sonunda ayar dosyasına yapıştırılacak hazır `Directory` bloğunu yazar (`BootstrapAdmins` olarak sizin hesabınızla).

LDAPS'i de denemek için `.\check-directory.ps1 -TestLdaps`. Sertifika deposunda akıllı kartlı bir sertifika (ör. e-imza) olan bilgisayarlarda LDAPS her bağlantıda Windows'un **akıllı kart** penceresini açar. Bu yüzden varsayılan 389 + Kerberos şifrelemesidir.

**Bu dosya sunucudaki tek ayar yeridir.** Güncellemeler onu hiçbir zaman ezmez.

Parolanın dosyada hiç durmaması isteniyorsa BT ile konuşun: PostgreSQL'e uygulama havuzunun Windows hesabıyla (Kerberos/GSSAPI) parolasız bağlanılabilir. Bu, veritabanı sunucusunda ayar gerektirir.

### 3.3 Betiği yeniden çalıştırın

```powershell
.\deploy-iis.ps1 -HostName costcast.kurum.local
```

Betik sırasıyla şunları yapar:
1. Sunucuda gerekenleri kontrol eder. Eksik varsa ne eksik olduğunu söyleyip durur.
2. `CostCast` uygulama havuzunu oluşturur: "No Managed Code", her zaman çalışır, boşta kapanmaz.
3. `CostCast` sitesini oluşturur ve hem Anonim hem Windows kimlik doğrulamayı açar. İkisi de gereklidir: sayfalar herkese açık yüklenir ve oturumu uygulama kontrol eder; "Windows ile giriş" Windows kimliğini kullanır.
4. Klasörlerin izinlerini ayarlar.
5. Siteyi bakıma alır (kullanıcılar birkaç saniye "CostCast güncelleniyor" sayfası görür).
6. Eski sürümü yedekler.
7. Veritabanını günceller. Bağlantı parolası komut satırına yazılmaz, işlem listesinde görünmez.
8. Yeni sürümü kopyalar ve siteyi açar.
9. `/api/health` adresini kontrol eder. Veritabanına ulaşılamıyorsa söyler.

Tarayıcıda `http://costcast.kurum.local` (ya da `http://<sunucu>`) adresini açın. **BootstrapAdmins**'e yazdığınız hesapla giriş yapın.

### Betik seçenekleri

| Seçenek | Varsayılan | Açıklama |
|---|---|---|
| `-Root` | `C:\CostCast` | Kurulum klasörü |
| `-SiteName` / `-AppPool` | `CostCast` | IIS site ve uygulama havuzu adı |
| `-Port` | `80` | HTTP portu (yalnızca site ilk oluşturulurken kullanılır) |
| `-HostName` | — | Sitenin adı, ör. `costcast.kurum.local` |
| `-CertificateThumbprint` | — | HTTPS için sertifika parmak izi ([Bölüm 4](#4-https-ve-sertifika)) |
| `-HttpsPort` | `443` | HTTPS portu |
| `-DisableHttps` | — | HTTPS'i kaldırıp yalnızca HTTP'ye döner |
| `-Rollback` | — | Son yedeği geri yükler ([Bölüm 6](#6-geri-alma)) |
| `-KeepBackups` | `5` | Saklanacak yedek sayısı |
| `-SkipMigrations` / `-SkipHealthCheck` | — | Yalnızca sorun giderirken |

---

## 4. HTTPS ve sertifika

CostCast hem HTTP hem HTTPS ile çalışır; sertifika daha sonra da eklenebilir.

**Sertifika olmadan (HTTP)** her şey çalışır, ama:
- **Parola girişi:** kurum parolası ağda okunabilir biçimde gider. Giriş sayfası bunu kullanıcıya bir uyarıyla söyler ve "Windows ile giriş"i önerir.
- **Oturum çerezi:** ağı dinleyen biri tarafından kopyalanabilir.

Kurulum betiği HTTP ile her çalıştığında da bunu hatırlatır.

**Önerimiz:** HTTPS. BT'den bir kez sertifika almak yeterlidir; uygulamada ve kullanıcı tarafında başka bir değişiklik gerekmez.

### 4.1 Sertifikayı alın

Sertifika kurumun **iç sertifika yetkilisinden** (çoğunlukla Active Directory Sertifika Hizmetleri) alınır. BT'ye şunları iletin:

- **Ad (SAN / DNS Name):** kullanıcıların tarayıcıya yazacağı ad, ör. `costcast.kurum.local`. İsterseniz sunucunun kendi adı da eklenebilir. Ad, tarayıcıya yazılanla **tam olarak** aynı olmalı; değilse tarayıcı "sertifika adı uyuşmuyor" hatası verir.
- **Kullanım:** Sunucu kimlik doğrulaması (Server Authentication), şablon genellikle *Web Server*.
- **Teslim biçimi:** sunucunun "Yerel Bilgisayar → Kişisel" deposuna kurulu olarak, ya da parolalı bir `.pfx` dosyası.

`.pfx` dosyası geldiyse sunucuda yönetici PowerShell'de:

```powershell
Import-PfxCertificate -FilePath C:\Temp\costcast.pfx -CertStoreLocation Cert:\LocalMachine\My -Password (Read-Host 'PFX parolası' -AsSecureString)
```

Sertifikayı sunucunun kendisi isteyecekse: `certlm.msc` → **Kişisel** → **Sertifikalar** → sağ tık → **Tüm Görevler** → **Yeni Sertifika İste…**. *Web Server* şablonunu seçip **Konu Alternatif Adı**na DNS adını ekleyin.

### 4.2 Parmak izini (thumbprint) bulun

```powershell
Get-ChildItem Cert:\LocalMachine\My | Format-List Subject, DnsNameList, NotAfter, Thumbprint, HasPrivateKey
```

Doğru sertifikada **DnsNameList** sitenin adını içermeli, **HasPrivateKey** `True` olmalı ve **NotAfter** ileri bir tarih olmalı. **Thumbprint** değerini kopyalayın.

### 4.3 HTTPS'i açın

```powershell
.\deploy-iis.ps1 -HostName costcast.kurum.local -CertificateThumbprint 3F2A9C...E1
```

Betik şunları yapar:
- **Bağlama:** siteye 443 portunda HTTPS bağlaması ekler ve sertifikayı bağlar. `-HostName` verilmişse SNI ile, böylece aynı sunucuda başka HTTPS siteleri de olabilir.
- **Yalnızca HTTPS modu:** CostCast'i bu moda alır:
  - HTTP adresleri HTTPS'e yönlendirilir. Yalnızca `/api/health` betiğin kendi kontrolü için HTTP'de kalır.
  - Tarayıcılara 30 gün boyunca HTTPS kullanmaları söylenir (HSTS).
  - Oturum çerezi HTTP üzerinden hiç gönderilmez.
- **Ayarın kaydı:** bu ayar uygulama havuzunun ortam değişkenlerinde (`Security__HttpsOnly`, `Security__HttpsPort`) tutulur. Sonraki güncellemelerde parametre vermeseniz de korunur.

### 4.4 İstemcilerin sertifikaya güvenmesi

Etki alanındaki bilgisayarlar kurumun iç sertifika yetkilisine genellikle Grup İlkesi ile zaten güvenir. Tarayıcı "bağlantınız gizli değil" ya da `NET::ERR_CERT_AUTHORITY_INVALID` diyorsa, kök sertifikanın istemcilere dağıtılması gerekir (BT, Grup İlkesi ile).

### 4.5 Windows ile girişin sorunsuz çalışması

- **Yerel intranet bölgesi:** site, tarayıcıların "Yerel intranet" bölgesinde olmalı; yoksa tarayıcı Windows oturumunu göndermez ve parola sorar. BT bunu Grup İlkesi ile ekler: *Site to Zone Assignment List* → `https://costcast.kurum.local` = `1`.
- **SPN (Kerberos için):** site kendi adıyla yayımlanıyorsa (`costcast.kurum.local`), Kerberos için bu adın sunucunun bilgisayar hesabına kaydedilmesi gerekir. Etki alanı yöneticisi şunu çalıştırır:
  ```powershell
  setspn -S HTTP/costcast.kurum.local KURUM\SUNUCUADI$
  ```
  SPN yoksa giriş yine de NTLM ile çalışır, yalnızca daha az verimlidir.

### 4.6 Kontrol

- **Tarayıcı:** `https://costcast.kurum.local` adresinde kilit simgesi görünmeli. `http://` ile açılınca HTTPS'e geçmeli.
- **Sunucu:** `netsh http show sslcert` çıktısında 443 bağlaması ve doğru parmak izi görünmeli.
- **Uygulama:** giriş sayfasındaki "bağlantı şifrelenmiyor" uyarısı artık **görünmemeli**.

### 4.7 Sertifika yenileme

Sertifikanın süresi dolmadan BT'den yenisini alın ve [4.1](#41-sertifikayı-alın)'deki gibi sunucuya kurun. Sonra betiği yeni parmak iziyle çalıştırın:

```powershell
.\deploy-iis.ps1 -HostName costcast.kurum.local -CertificateThumbprint <yeni-parmak-izi>
```

Betik eski sertifikayı bağlamadan çıkarıp yenisini bağlar. Ardından eski sertifikayı `certlm.msc` ile silebilirsiniz.

### 4.8 HTTP'ye geri dönme (gerekirse)

```powershell
.\deploy-iis.ps1 -DisableHttps
```

**Dikkat:** siteyi daha önce HTTPS ile açmış tarayıcılar 30 gün boyunca HTTP'yi kabul etmez (HSTS). Bu süre içinde "siteye ulaşılamıyor" görebilirler. Bu yüzden sertifika sorunlarında HTTP'ye dönmek yerine sertifikayı yenilemek daha iyidir.

---

## 5. Güncelleme

Yeni paketi sunucuya kopyalayıp açın ve betiği yönetici PowerShell'de **aynı parametrelerle** çalıştırın:

```powershell
.\deploy-iis.ps1 -HostName costcast.kurum.local
```

HTTPS ayarı korunur; parmak izini yeniden vermeniz gerekmez.

**Önemli:** güncelleme veritabanını da güncelleyebilir. Önce veritabanının yedeğini alın:

```powershell
pg_dump -Fc -h db01.kurum.local -U costcast -f costcast-2026-12-03.dump costcast
```

**Kopyalama yarıda kalırsa** (kilitli dosya, disk dolu): betik eski sürümü yedekten geri koyar ve siteyi **bakımda bırakır**. Böylece yarım bir sürüm açılmaz. Sorunu giderip betiği yeniden çalıştırın ya da eski sürümü açmak için `-Rollback` kullanın.

---

## 6. Geri alma

```powershell
.\deploy-iis.ps1 -Rollback
```

Son yedeği (`C:\CostCast\backups\`) geri yükler. **Veritabanı değişiklikleri geri alınmaz.** Başarısız sürüm veritabanını değiştirdiyse, güncelleme öncesi aldığınız `pg_dump` yedeğini de geri yükleyin:

```powershell
pg_restore --clean -h db01.kurum.local -U costcast -d costcast costcast-2026-12-03.dump
```

---

## 7. Azure DevOps bağlantısı

CostCast iki şey için Azure DevOps Server'a bağlanır:
- her PM'in projelerini listeler, böylece bir CostCast projesi bir Azure DevOps projesine bağlanabilir;
- toplantı notlarını o projede iş öğesi (görev) olarak yayımlar.

Her kullanıcı kendi **kişisel erişim anahtarıyla (PAT)** bağlanır; CostCast için ayrıca bir hesap gerekmez.

1. `appsettings.Production.json` içinde ayarları girin:
   - `AzureDevOps:BaseUrl`: koleksiyon adresi, ör. `https://azuredevops.kurum.local/KurumKoleksiyonu`
   - `"Enabled": true`
2. `iisreset` çalıştırın.
3. Her PM, Azure DevOps'ta kendi anahtarını oluşturur. Yol: resminiz → *Security* → *Personal access tokens* → *New Token*. Gereken kapsamlar:
   - **Work Items: Read & write**
   - **Project and Team: Read**
4. PM, anahtarı CostCast'te **Hesabım** sayfasına (sağ üstte adınız) girer. CostCast anahtarı sunucuyla kontrol eder, şifreli saklar ve bir daha göstermez.
5. **Süre dolunca:** CostCast bunu hem Hesabım'da hem bekleyen notlarda söyler. Notlar, yeni anahtar girilince yayımlanır.

BT'ye sorun: kişisel erişim anahtarları açık mı, en uzun süresi ne?

Anahtarlar `C:\CostCast\keys` klasöründeki anahtarlarla şifrelenir. Bu klasör kaybolursa herkesin anahtarını yeniden girmesi gerekir; başka veri etkilenmez.

---

## 8. Sunucudaki klasörler

| Klasör | İçerik | Kimler erişebilir |
|---|---|---|
| `C:\CostCast\app` | Site ve `appsettings.Production.json` | Ayar dosyası: Yöneticiler, SYSTEM, kurulumu yapan, uygulama havuzu (okuma) |
| `C:\CostCast\keys` | Oturum çerezi ve Azure anahtarlarını şifreleyen anahtarlar (DPAPI ile korunur) | Yöneticiler, SYSTEM, uygulama havuzu |
| `C:\CostCast\logs` | Günlük kayıt dosyaları (`costcast-YYYYMMDD.log`, son 30 gün) | Yöneticiler, SYSTEM, uygulama havuzu |
| `C:\CostCast\backups` | Önceki sürümler (son 5). Ayar dosyasının kopyalarını da içerir. | Yöneticiler, SYSTEM |

**Kayıtlarda neler var:** her istek (kim, ne, kaç ms), girişler, hatalı girişler, çıkışlar ve hatalar. Parolalar, anahtarlar ve veritabanı bağlantısı kayda **yazılmaz**.

**Hatalı parola denemeleri:** aynı hesap için aynı bilgisayardan 15 dakikada 5'ten fazla hatalı deneme yapılırsa CostCast bekletir. Böylece kurum hesabının dizinde kilitlenmesi önlenir.

---

## 9. Sorun giderme

| Belirti | Neden / ne yapılmalı |
|---|---|
| **HTTP 500.19** | Hosting Bundle eksik ya da IIS'ten önce kurulmuş. Bundle'ı yeniden kurup `iisreset` çalıştırın. |
| **HTTP 500.30 / 502.5** | Uygulama başlayamadı. Bakılacak yerler:<br>• `C:\CostCast\logs` içindeki son dosya<br>• Olay Görüntüleyicisi → Windows Günlükleri → Uygulama (kaynak: *IIS AspNetCore Module V2*)<br>Çoğunlukla ayar dosyasında yazım hatası ya da veritabanına erişim sorunudur. |
| **Betik "database does not answer" diyor** | Kontrol edilecekler:<br>• bağlantı ayarı<br>• PostgreSQL'e erişim (güvenlik duvarı)<br>• veritabanı sunucusundaki `pg_hba.conf` |
| **Giriş: "Kurum dizinine ulaşılamıyor"** | LDAP sunucusu ya da portu (389) yanlış, ya da güvenlik duvarı engelliyor. Sunucuda `check-directory.ps1` ile kontrol edin. LDAPS (`UseSsl: true`) kullanılıyorsa: etki alanı denetleyicisinin sertifikası IIS sunucusunda güvenilir olmalı. |
| **Windows ile girişte parola soruluyor** | Site "Yerel intranet" bölgesinde değil ([4.5](#45-windows-ile-girişin-sorunsuz-çalışması)). |
| **"Hesabınız CostCast'te tanımlı değil"** | Kişi dizinde var ama CostCast'e eklenmemiş. Bir yönetici **Kullanıcılar** sayfasından ekler. |
| `NET::ERR_CERT_COMMON_NAME_INVALID` | Sertifikanın adı tarayıcıya yazılan adla aynı değil ([4.1](#41-sertifikayı-alın)). |
| `NET::ERR_CERT_AUTHORITY_INVALID` | İstemci iç sertifika yetkilisine güvenmiyor ([4.4](#44-istemcilerin-sertifikaya-güvenmesi)). |
| **Her güncellemeden sonra herkes yeniden giriş yapıyor** | `C:\CostCast\keys` klasörüne uygulama havuzu yazamıyor. Betiği yeniden çalıştırmak izinleri düzeltir. |
| **Sertifika bağlanırken betik hata veriyor** | Thumbprint'te boşluk ya da görünmeyen karakter olabilir. Değeri [4.2](#42-parmak-izini-thumbprint-bulun)'deki komuttan yeniden kopyalayın. Sertifikanın **HasPrivateKey** değeri `True` olmalı. |

---

## 10. Kurulum kontrol listesi

- [ ] Sunucu özellikleri kuruldu: IIS, Windows kimlik doğrulama, Application Initialization.
- [ ] ASP.NET Core 10 Hosting Bundle IIS'ten **sonra** kuruldu ve `iisreset` çalıştırıldı.
- [ ] PostgreSQL'de `costcast` veritabanı ve kullanıcısı oluşturuldu; sunucudan erişilebiliyor.
- [ ] DNS kaydı (`costcast.kurum.local`) sunucuyu gösteriyor.
- [ ] Betik ilk kez çalıştırıldı ve ayar dosyası **yönetici olarak** dolduruldu (`CHANGE_ME` kalmadı).
- [ ] İlk yönetici hesabı `BootstrapAdmins`'e yazıldı.
- [ ] Betik ikinci kez çalıştırıldı; sağlık kontrolü "Site is up and the database answers" dedi.
- [ ] Sertifika:
  - [ ] alındı ve kuruldu
  - [ ] `-CertificateThumbprint` ile bağlandı
  - [ ] tarayıcıda kilit simgesi görünüyor
- [ ] Windows ile giriş:
  - [ ] Grup İlkesi ile intranet bölgesine eklendi
  - [ ] gerekiyorsa SPN kaydedildi
- [ ] İlk yönetici giriş yaptı ve diğer kullanıcıları ekledi.
- [ ] Veritabanı yedekleme planı BT ile konuşuldu.
