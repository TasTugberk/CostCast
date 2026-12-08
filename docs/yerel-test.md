# CostCast'i kendi bilgisayarınızda test etme (IIS olmadan)

Bu yönerge CostCast'i kapalı ağdaki kendi bilgisayarınızda çalıştırmak içindir. Amaç üç şeyi denemek:

- **Active Directory (AD) ile giriş:** kullanıcı adı ve parolayla, şifreli bağlantı üzerinden (389 + Kerberos; isterseniz LDAPS da denenebilir);
- **Windows oturumuyla giriş:** parola yazmadan;
- **uygulamanın tüm ekranları.**

IIS gerekmez. Uygulama kendi içindeki web sunucusuyla, yalnızca sizin bilgisayarınızdan açılan `http://localhost:5080` adresinde çalışır. Sunucuya kurulum için ayrı kılavuz var: `docs/kurulum-iis.md`.

---

## 1. Gerekenler

| Ne | Not |
|---|---|
| **Etki alanına bağlı Windows bilgisayar** | Bilgisayara **etki alanı hesabınızla** girmiş olmalısınız (yerel hesapla değil). |
| **.NET 10** | SDK ya da *ASP.NET Core 10 Runtime* yeterli. Betik kontrol eder. |
| **PostgreSQL 17** | Bu bilgisayarda kurulu ve çalışıyor olmalı. Kurulumda belirlediğiniz **`postgres` kullanıcısının parolasını** bilmeniz gerekir. |
| **Etki alanı denetleyicisine erişim** | 389 portu (LDAPS denenecekse 636). Betik kontrol eder. |
| **Paket** | `CostCast-<sürüm>.zip` (internetli bilgisayarda hazırlanır). |

Yönetici (administrator) yetkisi **gerekmez**.

---

## 2. Paketi bilgisayara koyun

1. `CostCast-<sürüm>.zip` dosyasını kapalı ağdaki bilgisayara kopyalayın.
2. Örneğin `C:\CostCastTest` klasörüne açın. Klasörde şunlar olmalı:

   ```
   app\                     uygulama
   migrate\                 (sunucu kurulumu içindir, burada kullanılmaz)
   yerel-test.ps1           kurar ve başlatır
   check-directory.ps1      AD ayarlarını bulur, bağlantıyı dener
   YEREL-TEST.md            bu yönerge
   version.txt
   ```

---

## 3. İlk çalıştırma: kurulum ve başlatma

1. **PowerShell**'i açın (Başlat › "PowerShell"; yönetici olarak açmanız gerekmez).
2. Şunları yazın:

   ```powershell
   cd C:\CostCastTest
   powershell -ExecutionPolicy Bypass -File .\yerel-test.ps1
   ```

   `-ExecutionPolicy Bypass`, Windows'un başka bilgisayardan kopyalanan betikleri engellemesini yalnızca bu komut için aşar. Ayar değiştirmez.

3. Betik sırayla şunları yapar:

   | Adım | Ne olur | Sizden istenen |
   |---|---|---|
   | .NET kontrolü | ASP.NET Core 10'un kurulu olduğuna bakar. | — |
   | PostgreSQL | `costcast` adında bir veritabanı kullanıcısı ve veritabanı oluşturur. Veritabanı parolasını kendisi üretir. | **`postgres` parolasını bir kez yazın.** |
   | Active Directory | Etki alanını, etki alanı denetleyicisini ve gerekli ayarları bulur. Sizin oturumunuzla, Kerberos ile şifreli bağlanır ve adınızı ve e-postanızı dizinden okur. Hiçbir şey değiştirmez, parola sormaz. | — |
   | Ayarlar | Bulunan her şeyi `yerel-ayarlar.json` dosyasına yazar. **Sizin hesabınız CostCast'in ilk yöneticisi olur.** | — |
   | Başlatma | CostCast'i başlatır, veritabanı tablolarını oluşturur, hazır olunca tarayıcıyı açar. | — |

   Beklenen çıktı (değerler sizin etki alanınıza göre değişir):

   ```
   [OK]   Domain: KURUM (kurum.local), user: ad.soyad
   [OK]   Base DN: DC=kurum,DC=local
   [OK]   kurum.local port 389 reachable
   [OK]   Signed in to the directory on port 389 and found: Ad Soyad, ad.soyad@kurum.gov.tr
   [OK]   Port 389 is signed and encrypted (Kerberos): the password never travels, no certificate needed.
   [OK] Ayarlar yazildi: C:\CostCastTest\yerel-ayarlar.json
   ==> CostCast baslatiliyor: http://localhost:5080
   [OK] CostCast calisiyor, veritabani bagli: http://localhost:5080
   ```

   > **Akıllı kart penceresi** bu varsayılan kurulumda çıkmaz. Yalnızca LDAPS seçilirse çıkar; ayrıntısı aşağıda, "LDAPS'i denemek" bölümünde.

4. **PowerShell penceresini kapatmayın.** CostCast o pencere açık kaldığı sürece çalışır. Durdurmak için o pencerede **Ctrl+C**.

---

## 4. Giriş testleri (AD)

Tarayıcı `http://localhost:5080` adresini açar. Açmazsa adresi kendiniz yazın; Edge ya da Chrome kullanın.

| # | Test | Nasıl | Beklenen |
|---|---|---|---|
| 1 | **Windows oturumuyla giriş** | Giriş ekranında **"Windows oturumuyla devam et"** | Parola sorulmadan girersiniz. Sağ üstte AD'deki adınız (kullanıcı adınız değil) ve **Yönetici** yazar. |
| 2 | **Çıkış** | Sağ üstte **Çıkış** | Giriş ekranına döner. |
| 3 | **Kullanıcı adı + parola** | Giriş ekranında kullanıcı adınızı ve Windows parolanızı yazın. Üç biçim de kabul edilir: `ad.soyad`, `KURUM\ad.soyad`, `ad.soyad@kurum.local`. | Girersiniz. Parola etki alanı denetleyicisinde Kerberos ile doğrulanır; ağda parola gitmez. |
| 4 | **Yanlış parola** | Bir kez yanlış parola yazın. | "Kullanıcı adı ya da parola hatalı." mesajı çıkar. **5 kez üst üste** yanlış girilirse 15 dakika beklenir; bu bir güvenlik önlemidir. Etki alanı hesabınızın kilitlenmemesi için yanlış parola denemesini 1–2 kez ile sınırlı tutun. |
| 5 | **Tanımlı olmayan kullanıcı** | CostCast'e eklenmemiş bir iş arkadaşınız kendi hesabıyla girmeyi denesin (sizin bilgisayarınızda, `http://localhost:5080`). | "Hesabınız CostCast'te tanımlı değil" mesajı. |
| 6 | **Kullanıcı ekleme** | **Kullanıcılar** sayfası › iş arkadaşınızın hesabı (ör. `KURUM\ali.veli`) › rol: *Proje yöneticisi* › **Ekle**. Sonra 5. testi tekrarlayın. | Girebilir. Adı ve e-postası AD'den gelir. Yalnızca kendi projelerini görür. |
| 7 | **Kullanıcıyı kapatma** | **Kullanıcılar**'da o kullanıcının **Aktif** işaretini kaldırın. | Bir sonraki tıklamasında oturumu kapanır. |

Giriş ekranında **"Bu bağlantı şifrelenmiyor (HTTPS değil)"** uyarısı görmeniz normaldir. Tarayıcı ile CostCast arası bu testte HTTP'dir; zaten aynı bilgisayardasınız. **CostCast ile etki alanı denetleyicisi arasındaki** bağlantı ise Kerberos ile şifrelidir.

### LDAPS'i denemek (isteğe bağlı)

Varsayılan bağlantı 389 portu üzerinden Kerberos ile imzalı ve şifrelidir: parola ağda hiç gitmez, sertifika gerekmez. LDAPS'te (636) ise parola TLS tüneli içinde gider ve etki alanı denetleyicisinde sertifika gerekir.

**Akıllı kart uyarısı:** Windows sertifika deponuzda anahtarı akıllı kartta duran bir sertifika varsa (ör. e-imza), Windows **her LDAPS bağlantısında akıllı kart penceresi** açar. CostCast bunu engelleyemiyor; denendi, olmadı. Bu durumda LDAPS'i bu bilgisayarda kullanamazsınız.

Yine de denemek için:
1. `.\check-directory.ps1 -TestLdaps`: pencere açılırsa **İptal**'e basın. LDAPS çalışıyorsa çıktıda `port 636` görünür.
2. `yerel-ayarlar.json` içinde `"Port": 636` ve `"UseSsl": true` yapın, CostCast'i yeniden başlatın.
3. Geri almak için: `"Port": 389`, `"UseSsl": false`.

---

## 5. Genel arayüz testleri

Önerilen sıra; her adım bir sonrakine veri hazırlar.

0. **Kendinize proje yöneticisi rolü verin:** ilk girişte yalnızca **Yönetici**siniz; proje açmak için proje yöneticisi gerekir. **Kullanıcılar** sayfasında kendi satırınızda **Proje yöneticisi** kutusunu işaretleyin. Bu yapılmadan **Yeni proje** sayfası sizi buraya yönlendirir.
1. **Unvanlar ve Maliyetler:**
   - sayfanın bugün geçerli tabloyla (**şu an geçerli**) açıldığını görün; ileri tarihli tablolar **ileri tarihli** yazar. Dörtten fazla tablo olduğunda eskiler **Daha eski tablolar** listesine geçer;
   - unvan tutarlarına bakın: USD, altında küçük puntoyla TL karşılığı;
   - unvanların altındaki **Varsayılan maaş güncellemeleri**'nde oranları aylara göre değiştirin (örneğin Ocak %10, Temmuz %8; boş ay artışsızdır) ve **Kaydet**;
   - bir **birim** ekleyin;
   - bir tutara tıklayın (ya da **Yeni tutarlar gir**): yeni tablo son kayıttan hazırlanır; bir tutarı değiştirip **Kaydet**'e basın. Açılan soruda taslak Rev'lerin teklifinin yeni tutarlarla nasıl değişeceği listelenmeli (geçerlilik ayı Temmuz gibi bir maaş güncellemesi ayıysa çoğu düşer); sonra kaydedin.
   - **Gider kategorileri** (yönetici menüsü): bir kategori ekleyin, adını ve sırasını değiştirin, birini pasif yapın. Kullanılan bir kategorinin silinemediğini görün.
2. **Projeler › + Yeni proje:** ad, müşteri, başlangıç, süre, proje yöneticisi ve birim seçip oluşturun. Zorunlu alanların kırmızı `*` ile işaretli olduğunu, isteğe bağlı alanların (ikinci proje yöneticisi, son yanıt tarihi) işaretsiz olduğunu kontrol edin.
3. **Rev.0 › Maliyet hesabı:** birkaç personel satırı ve diğer gider ekleyip kaydedin. Diğer giderlerde kategori seçin (açıklama isteğe bağlı); fiyatlar USD girilir. Grafiğin **Yıllık** açıldığını, **Altı aylık**'a geçtiğini ve kategorilerin ayrı renklerle göründüğünü kontrol edin. Teklif tutarı USD, altında TL karşılığı görünmeli.
4. **Varsayımlar ve dönemler:** bir ayın maaş artışı oranını değiştirin, bir aya da yeni oran yazın. Teklif tutarının değiştiğini ve **"Varsayımlar ne kadar etkili?"** bölümünü kontrol edin.
5. **Rev özeti:**
   - müşterinin sözleşmesini (.docx) ve bizim sözleşmemizi yükleyin;
   - bir sözleşme değişikliği ve not ekleyin; maddeyi açıp **Maliyeti ya da süreyi etkiliyor mu?** sorusunu yanıtlayın (Maliyet, Süre, Maliyet ve süre, Etkilemiyor, Henüz bilinmiyor).
6. **Teklif belgesi:** ödeme planını girin, teklif mektubunu oluşturup indirin, Word'de açın. Tutarlar yalnızca USD olmalı.
7. **Rev özeti › Gönderildi olarak işaretle:** kontrol listesi tamamsa Rev dondurulur.
8. **Yeni Rev aç (Rev.1):**
   - müşterinin **değiştirilmiş** sözleşmesini yükleyin;
   - maliyette bir değişiklik yapın.
9. **Karşılaştır (Rev.0 ↔ Rev.1):**
   - teklif farkı köprüsüne bakın;
   - madde madde sözleşme değişikliklerine bakın;
   - "Bizim sözleşmemiz" görünümüne geçin.
10. **Pazarlık:** müşterinin istediği tutarı girin, bir senaryo kaydedin ve senaryodan yeni Rev açmayı deneyin.
11. **Proje sayfası › Sonuçlandır** (Kabul / Kaybedildi / İptal).
12. **Raporlar:** dönem seçin ve CSV indirin. Excel'de Türkçe karakterleri kontrol edin.
13. **Değişiklik kaydı:**
    - yaptığınız işlemlerin kişi ve zamanla listelendiğini görün;
    - proje sayfasından açınca **"← Proje sayfasına dön"** bağlantısını görün.
14. **Hesabım:** sayfaya bakın. Azure DevOps bu testte kapalı, o kısım çalışmaz; bu beklenen bir durumdur.
15. **Ekip** (takım lideri rolüyle): bir iş arkadaşınıza takım lideri rolü verin ve tüm projeleri gördüğünü kontrol edin.
16. **Telefon genişliği:** tarayıcı penceresini daraltın; tablolar ve menü kullanılabilir kalmalı.
17. **Bilgi düğmeleri ve Yardım:**
    - başlıkların yanındaki **ⓘ** düğmelerine tıklayın: açıklama açılmalı, Esc ya da dışarı tıklayınca kapanmalı; açıklamanın altındaki **Yardım'da daha fazlası** ilgili yardım bölümünü açmalı;
    - üst menüdeki **Yardım** bağlantısıyla Yardım sayfasını açın; içindekilerden bir bölüme gidin, aramaya "kurum payı" yazın;
    - adres çubuğuna `…/yardim#maliyet` yazın: sayfa doğrudan o bölümde açılmalı.
18. **Unvan tablosu ve maaş güncellemesi ayı** (takım lideri): **Yeni tutarlar gir**'e basın ve geçerlilik başlangıcını Ocak ya da Temmuz yapın; o ayın artışının uygulanmayacağını söyleyen uyarı çıkmalı. Vazgeç'e basın.
19. **Pazarlık hedefi:** hedef tutar alanına teklif tutarından büyük bir sayı yazın; kaydedilmemeli ve uyarı çıkmalı.
20. **Kaydetmeden çıkmak:** Maliyet hesabında bir sayıyı değiştirin; ekranın altında kaydet çubuğu ve teklife etkisi görünmeli. Kaydetmeden başka bir sekmeye ya da menüye tıklayın; "Değişiklikleriniz henüz kaydedilmedi" penceresi çıkmalı. **Sayfada kal** sayfada bırakmalı, **Kaydetmeden ayrıl** değişikliği kaydetmeden geçmeli. Tarayıcının **Geri** düğmesine basınca da aynı pencere çıkmalı. Aynısını Pazarlık'ta kaydedilmemiş bir senaryoyla deneyin.
21. **Yenileme sonrası geri yükleme:** Maliyet hesabında bir değişiklik yapıp sayfayı yenileyin (tarayıcı sorarsa ayrılın). Sayfa açılınca "Kaydedilmemiş değişiklikleriniz kaldı" şeridi çıkmalı; **Geri yükle** değişikliği geri getirmeli, **Yok say** silmeli.
22. **Uygulanan senaryo:** Pazarlık'ta bir senaryoyu kaydedip taslak Rev'e uygulayın; listede adıyla ve "Rev'e uygulandı" etiketiyle görünmeli. Satırlardaki çalışma oranını (%) değiştirince teklif ve efor değişmeli.
23. **Raporlarda filtre:** Raporlar'daki Projeler tablosunda arama, durum ve proje yöneticisi filtrelerini deneyin; **CSV indir** yalnızca süzülen projeleri indirmeli.
24. **Oturumun sona ermesi:** Bir sekmede çıkış yapın, diğer sekmede bir işlem yapın; giriş sayfası "Oturumunuz sona erdi" notuyla açılmalı ve giriş yapınca aynı sayfaya dönülmeli.
25. **Koyu tema:** Üst çubukta, adınızın yanındaki ay düğmesine basın; tüm ekranlar koyu renklere geçmeli, sayfayı yenileyince koyu kalmalı. Rev'lerde, Unvanlar'da, Pazarlık'ta ve Raporlar'da yazıların, durum etiketlerinin ve grafiklerin okunabildiğini kontrol edin; teklif belgesi önizlemesi beyaz kâğıt olarak kalmalı. **Hesabım › Görünüm**'de "Bilgisayarın ayarı"nı seçince Windows'un açık/koyu ayarına uymalı.
26. **Düzeltmek ve silmek:** Rev özetinde bir not ekleyin, **Düzelt** ile değiştirin ("düzenlendi" yazmalı) ve **Sil** ile silin. Açık konular kutusuna bir konu ekleyin ve bir maddenin altındaki **Açık konu ekle** ile maddeye bağlayın; konu proje sayfasında da görünmeli, **Düzelt** ve **Sil** çalışmalı. Rev başlığında son yanıt tarihini **Değiştir** ile güncelleyin. Proje sayfasında **Proje adını ya da müşteriyi düzelt**'i deneyin. Unvanlar'da yeni bir unvan ekleyin: tutarı şu an geçerli tabloda da görünmeli (0 değil); adını düzeltip silin. Birimlerde **Adları düzelt ya da sil**: kullanılan birim silinmemeli. Yanlışlıkla kaydedilen son tabloyu **Bu tabloyu sil** ile kaldırın.
27. **Yanlışlıkla açılanı silmek:** Yeni bir deneme projesi açın ve proje sayfasındaki **Projeyi sil** ile silin; Projeler listesinden kalkmalı, Değişiklik kaydında "Proje silindi" görünmeli. Teklifi gönderilmiş bir projede **Projeyi sil** görünmemeli. Gönderilmiş bir Rev'den sonra yeni Rev açın ve Rev özetindeki **Bu Rev'i sil** ile silin; proje önceki Rev'e dönmeli.

Bulduğunuz her sorunu şunlarla not edin:
- hangi sayfa ve hangi adım;
- ne beklediniz, ne oldu;
- varsa ekran görüntüsü;
- saat (günlükte bulmak için).

---

## 6. Durdurma, yeniden başlatma, yeni sürüm

| Ne | Nasıl |
|---|---|
| **Durdurma** | CostCast'in çalıştığı PowerShell penceresinde **Ctrl+C**. |
| **Yeniden başlatma** | Aynı komut: `powershell -ExecutionPolicy Bypass -File .\yerel-test.ps1`. Kurulum adımları atlanır, doğrudan başlar. Verileriniz durur. |
| **Yeni sürüm** | CostCast'i durdurun. Yeni zip'i **aynı klasöre** açın, dosyaların üzerine yazılsın. `yerel-ayarlar.json` ve `veri\` klasörü pakette olmadığı için korunur. Sonra başlatın; veritabanı değişiklikleri ilk başlatmada uygulanır. |
| **Ayarları yeniden bulma** | `.\yerel-test.ps1 -Reset`: AD ayarları yeniden bulunur, veritabanı parolası yenilenir. Veritabanındaki veriler **silinmez**. |
| **Başka port** | `.\yerel-test.ps1 -Port 5090` |
| **Başka etki alanı denetleyicisi** | `.\yerel-test.ps1 -Reset -LdapServer dc02.kurum.local` |

Dosyalar:

| Dosya / klasör | İçerik |
|---|---|
| `yerel-ayarlar.json` | Veritabanı bağlantısı (parolasıyla), AD ayarları. Elle düzenlenebilir; bir sonraki başlatmada geçerli olur. |
| `veri\logs\` | Günlükler (`costcast-<tarih>.log`). Kim ne zaman girdi, hatalar. |
| `veri\keys\` | Oturum çerezlerinin anahtarları. Silinirse herkesin oturumu kapanır; başka zararı yoktur. |

---

## 7. Sorun giderme

| Belirti | Sebep ve çözüm |
|---|---|
| **"ASP.NET Core 10 calisma ortami bulunamadi"** | .NET 10 SDK'yı ya da ASP.NET Core 10 Runtime'ı kurun. `dotnet --list-runtimes` çıktısında `Microsoft.AspNetCore.App 10.x` görünmeli. |
| **"psql.exe bulunamadi"** | PostgreSQL farklı bir klasöre kurulmuş. Yolunu verin: `.\yerel-test.ps1 -PgBin "D:\PostgreSQL\17\bin"` |
| **"Veritabani olusturulamadi"** | `postgres` parolası yanlış, ya da PostgreSQL hizmeti çalışmıyor (Hizmetler › `postgresql-x64-17` › Başlat). PostgreSQL başka bir portta çalışıyorsa: `-PgPort 5433`. |
| **"This Windows session is not a domain account"** | Bilgisayara yerel hesapla girilmiş. Etki alanı hesabıyla girin. |
| **"CostCast cannot reach the directory"** | 389 portu kapalı ya da etki alanı denetleyicisi Kerberos şifrelemesini kabul etmiyor. 636 açıksa `.\check-directory.ps1 -TestLdaps` ile LDAPS'i deneyin; BT'ye de danışın. |
| **Akıllı kart penceresi açılıyor** | `yerel-ayarlar.json` içinde `UseSsl: true` (LDAPS) seçili. Sertifika deposunda e-imza gibi kartlı bir sertifika varsa Windows her LDAPS bağlantısında kartı ister; CostCast bunu kapatamıyor. `Port: 389`, `UseSsl: false` yapıp yeniden başlatın. |
| **"... was not found under DC=..."** | Hesabınız farklı bir ağaçta. `yerel-ayarlar.json` içinde `Directory.BaseDn` değerini BT'nin verdiği değerle değiştirin. |
| **"Windows oturumuyla devam et" parola soruyor ya da çalışmıyor** | Adres olarak `http://localhost:5080` kullanın (IP ya da bilgisayar adı değil). Yine olmuyorsa kullanıcı adı ve parolayla girin, sonra durumu bildirin. |
| **"Hesabınız CostCast'te tanımlı değil" (sizin hesabınız için)** | İlk yönetici olarak sizin hesabınız yazıldı (`yerel-ayarlar.json` › `Directory.BootstrapAdmins`). Başka bir hesapla oturum açtıysanız o hesabı buraya ekleyip yeniden başlatın. |
| **"Kurum dizinine ulaşılamadı"** | Etki alanı denetleyicisine o an ulaşılamıyor. `.\check-directory.ps1` ile kontrol edin. |
| **"CostCast ayaga kalkmadi"** | Betik günlüğün son satırlarını gösterir. Çoğunlukla veritabanı bağlantısıdır (PostgreSQL durmuş ya da parola değişmiş): `-Reset` ile yeniden kurun. |
| **Port kullanımda** | `-Port 5090` ile başka port seçin. |

---

## 8. Test bitince temizlik (isteğe bağlı)

1. CostCast'i durdurun (Ctrl+C) ve `C:\CostCastTest` klasörünü silin.
2. Veritabanını silmek için pgAdmin'de ya da şu komutla:

   ```powershell
   & "C:\Program Files\PostgreSQL\17\bin\psql.exe" -U postgres -c "DROP DATABASE costcast" -c "DROP ROLE costcast"
   ```
