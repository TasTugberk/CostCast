import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';

/*
 * Yardım: how CostCast works, for project managers, team leads and admins. One page with a contents list, a search
 * that narrows the sections, and an anchor per section (/yardim#maliyet) so other screens and people can link to it.
 * The texts describe the rules the code applies (RevService, CostEngine, ProjectService); keep them in step.
 */

interface Section { id: string; title: string; who?: string; body: ReactNode }

const tr = (s: string) => s.toLocaleLowerCase('tr-TR');

const SECTIONS: Section[] = [
  {
    id: 'baslarken', title: 'Başlarken',
    body: <>
      <p>CostCast, müşteriye verilen teklifin maliyetini hesaplar ve müşteriyle yapılan her tur yazışmayı bir <b>Rev</b> olarak saklar. İlk teklif <b>Rev.0</b>'dır; müşteri yeni bir sözleşme ya da yeni bir fiyat istediğinde Rev.1, Rev.2… açılır. Her Rev'de müşteriden gelen belge, maliyet hesabı, varsayımlar ve bizim teklif belgemiz bir arada durur.</p>
      <p>Tüm tutarlar <b>USD</b> girilir ve gösterilir. Altında küçük puntoyla yazan TL karşılığı, o Rev'in kuruyla hesaplanır ve yalnızca bilgi içindir.</p>
      <p>Formlarda kırmızı <b>*</b> ile işaretli alanlar zorunludur; işaretsiz alanlar boş bırakılabilir.</p>
      <p><b>Koyu tema:</b> CostCast bilgisayarınızın açık ya da koyu ayarına uyar. Üst çubuktaki ay/güneş düğmesiyle değiştirebilir, <Link to="/hesabim">Hesabım › Görünüm</Link>'den yeniden bilgisayarın ayarına bağlayabilirsiniz. Seçim o tarayıcıda saklanır.</p>
      <h3>Roller</h3>
      <table className="tbl help-tbl">
        <thead><tr><th>Rol</th><th>Ne yapar?</th></tr></thead>
        <tbody>
          <tr><td><b>Proje yöneticisi</b></td><td>Proje açar; yönettiği projelerde Rev açar, maliyeti girer, pazarlık senaryoları hazırlar, teklif belgesini oluşturur ve Rev'i gönderildi olarak işaretler. Yalnızca kendi (ve ortak yürüttüğü) projeleri görür.</td></tr>
          <tr><td><b>Takım lideri</b></td><td>Tüm projeleri, <b>Ekip</b> görünümünü ve <b>Değişiklik kaydı</b>nı görür. Unvan maliyetlerini, birimleri ve varsayılan oranları değiştirir.</td></tr>
          <tr><td><b>Yönetici</b></td><td>Takım liderinin yapabildiklerine ek olarak kullanıcıları ve rollerini, diğer gider kategorilerini yönetir.</td></tr>
        </tbody>
      </table>
      <p>Bir kişinin birden fazla rolü olabilir. Rolünüz yanlışsa yöneticinize başvurun.</p>
    </>
  },
  {
    id: 'surec', title: 'Bir teklifin yolculuğu',
    body: <>
      <ol className="help-steps">
        <li><b>Projeyi açın.</b> <Link to="/projeler/yeni">Projeler › + Yeni proje</Link>: ad, müşteri, proje yöneticisi, planlanan başlangıç, süre ve birimler. İsterseniz ikinci proje yöneticisini, müşterinin beklediği <b>son yanıt tarihini</b> ve <a href="#proje-sayfasi">Azure DevOps projesini</a> de seçin. Müşteriden ne geldiğini seçin (sözleşme taslağı ya da şartname). Proje <b>Rev.0</b> ile başlar.</li>
        <li><b>Müşterinin belgesini yükleyin.</b> Rev özetindeki <b>Müşterinin sözleşmesi</b> kutusuna müşterinin Word dosyasını (.docx) yükleyin. Rev.1 ve sonrasında maddeler önceki Rev'de gönderdiğimiz sözleşmeyle karşılaştırılır ve <a href="#maddeler">değişen maddeler</a> listelenir.</li>
        <li><b>Maliyeti girin.</b> <a href="#maliyet">Maliyet hesabı</a> sekmesinde birimlere personel ekleyin ve diğer giderleri girin, sonra <b>Değişiklikleri kaydet</b>'e basın. Yeni Rev'lerde önceki Rev'in hesabı kopyalanır; yalnızca değişenleri düzeltin.</li>
        <li><b>Varsayımları kontrol edin.</b> <a href="#varsayimlar">Varsayımlar ve dönemler</a> sekmesinde maaş güncellemeleri, fiyat artışı, süre, kurum payı, tolerans ve kur; değiştirdiyseniz <b>Varsayımları kaydet</b>.</li>
        <li><b>Gerekirse pazarlık edin.</b> Müşteri indirim isterse <a href="#pazarlik">Pazarlık</a> sekmesinde hedef tutarı girin ve senaryoları deneyin.</li>
        <li><b>Bizim sözleşmemizi yükleyin.</b> Müşterinin dosyasını Word'de izlenen değişiklikler açıkken düzenleyin ve Rev özetindeki <b>Bizim sözleşmemiz</b> kutusuna yükleyin.</li>
        <li><b>Teklif belgesini oluşturun.</b> <a href="#teklif-belgesi">Teklif belgesi</a> sekmesinde ayarları ve ödeme planını kontrol edin; değiştirdiyseniz önce <b>Ayarları kaydet</b>, sonra <b>Teklif belgesini oluştur</b>.</li>
        <li><b>Gönderildi olarak işaretleyin.</b> Belgeleri müşteriye her zamanki yoldan gönderin. Rev özetinde <b>Gönderildi olarak işaretle</b>'ye basın, <b>gönderim tarihini</b> seçin ve <b>İşaretle ve dondur</b> ile onaylayın. Rev dondurulur.</li>
        <li><b>Müşterinin yanıtı.</b> Yeni sözleşme ya da yeni fiyat isteği gelirse proje sayfasında ya da Rev özetinde <a href="#revler">Yeni Rev aç</a>'a basın; proje bitince <a href="#sonuc">sonuçlandırın</a>.</li>
      </ol>
      <p className="muted small">Ekranlarda değiştirdikleriniz kaydet düğmesine basana kadar kaydedilmez. Maliyet hesabında değişiklik yapınca ekranın altında kaydet çubuğu çıkar; değişikliğin teklife etkisini de gösterir. Kaydetmeden başka bir sekmeye ya da sayfaya geçmek isterseniz, tarayıcının <b>Geri</b> düğmesine bassanız da uygulama önce sorar (Pazarlık'ta kaydedilmemiş senaryo için de). Sayfa yenilenir ya da kapanırsa değişiklikler bu tarayıcıda saklanır; sayfayı yeniden açtığınızda <b>Geri yükle</b> ya da <b>Yok say</b> seçersiniz.</p>
    </>
  },
  {
    id: 'revler', title: "Rev'ler",
    body: <>
      <p>Her Rev bir tur yazışmadır: müşteriden gelen ve bizim yanıtımız. Proje sayfasındaki <b>Rev geçmişi</b> tüm turları sırayla gösterir.</p>
      <h3>Yeni Rev açmak</h3>
      <p>Proje açılırken müşteriden ne geldiği seçilir: <b>sözleşme taslağı</b> ya da henüz sözleşme yoksa <b>şartname</b>. Sonraki Rev'lerde iki seçenek vardır:</p>
      <ul>
        <li><b>Müşteriden yeni sözleşme geldi:</b> Word dosyasını Rev sayfasında yüklersiniz; değişen maddeler listelenir.</li>
        <li><b>Sözleşme değişmedi:</b> toplantıda indirim, süre ya da kapsam değişikliği istendi. Müşterinin isteğini kısaca yazmanız zorunludur.</li>
      </ul>
      <p><b>Yeni Rev aç</b> düğmesi, son Rev gönderildikten sonra proje sayfasında ve Rev özetinde görünür. Yeni Rev, <b>Hangi Rev'den kopyalansın?</b> alanında seçtiğiniz gönderilmiş Rev'den kopyalanır (önce son gönderilen seçilidir; müşteri daha eski bir teklife dönmek isterse onu seçin): personel, diğer giderler, varsayımlar ve ödeme planı aynen gelir; döviz kuru güncel varsayılan kurdur. O Rev'den sonra yeni unvan maliyetleri kaydedildiyse, güncel tutarlarla mı yoksa o Rev'in dondurulmuş tutarlarıyla mı devam edeceğinizi seçersiniz.</p>
      <h3>Taslak ve Gönderildi</h3>
      <p><b>Taslak</b> Rev değiştirilebilir. <b>Gönderildi</b> olarak işaretlenen Rev dondurulur: maliyet, varsayımlar, unvan maliyetleri ve belgeler değişmez; not ve açık konu eklemek her zaman mümkündür. Yeni Rev yalnızca son Rev gönderildikten sonra açılabilir.</p>
      <h3>Kilidi açmak</h3>
      <p>Gönderilmiş bir Rev'de hata fark ederseniz Rev özetinde <b>Kilidi aç</b>'a basın ve nedenini yazın; neden notlara eklenir ve Değişiklik kaydına geçer. Kilit yalnızca son Rev için ve proje sonuçlandırılmamışken açılabilir.</p>
      <h3>Karşılaştırma</h3>
      <p>Rev başlığındaki <b>… ile karşılaştır</b> düğmesi iki Rev'i yan yana gösterir: teklif farkının hangi kalemlerden geldiği, değişen maliyet kalemleri ve sözleşme farkları.</p>
    </>
  },
  {
    id: 'maddeler', title: 'Değişen maddeler',
    body: <>
      <p>Rev.1 ve sonrasında müşterinin Word dosyası yüklenince maddeler, önceki Rev'de müşteriye gönderdiğimiz <b>bizim sözleşmemizle</b> otomatik karşılaştırılır; böylece yalnızca müşterinin bizim önerimizden sonra değiştirdikleri listelenir. Önceki Rev'de bizim sözleşmemiz yüklenmediyse müşterinin önceki dosyasıyla karşılaştırılır; ekranda hangisiyle karşılaştırıldığı yazar. Her madde <b>Değişti</b>, <b>Yeni madde</b> ya da <b>Çıkarıldı</b> olarak işaretlenir. Bulunamayan bir değişikliği <b>+ Maddeyi elle ekle</b> ile ekleyin.</p>
      <p>Her madde için tek bir soru yanıtlanır: <b>Maliyeti ya da süreyi etkiliyor mu?</b></p>
      <ul>
        <li><b>Maliyet</b>, <b>Süre</b> ya da <b>Maliyet ve süre</b>: madde teklifi ya da takvimi etkiliyor; ilgili kalemi Maliyet hesabında güncelleyin.</li>
        <li><b>Etkilemiyor</b>.</li>
        <li><b>Henüz bilinmiyor</b>: geçicidir. Rev gönderilmeden önce başka bir seçeneğe çevrilmelidir.</li>
      </ul>
    </>
  },
  {
    id: 'maliyet', title: 'Maliyet nasıl hesaplanır?',
    body: <>
      <h3>Personel giderleri</h3>
      <p>Her satır bir unvan, kişi sayısı, başlangıç ayı, süre ve çalışma oranıdır. Satır, kişinin <b>çalıştığı her ay</b> için hesaplanır:</p>
      <p className="help-formula">aylık gider = kişi sayısı × çalışma oranı × unvanın o aydaki aylık maliyeti</p>
      <p>Örnek: 2 Uzman Araştırmacı, %50 çalışma oranı, aylık maliyet 3.000 $ ise o ay 2 × 0,5 × 3.000 = <b>3.000 $</b>. Proje süresini aşan aylar hesaba girmez.</p>
      <p>Unvanın aylık maliyeti <a href="#unvanlar">Unvanlar ve Maliyetler</a> tablosundan gelir ve <b>maaş güncellemesi</b> olan takvim aylarında artar. Örneğin Ocak %12 ve Temmuz %12 ise maliyet Ocak'ta %12, Temmuz'da yeniden %12 artar (bir yılda yaklaşık %25,4). Güncellemeler takvim ayına bağlıdır; projenin başlangıcı değişse de aynı aylarda olur. Bir ayda yeni bir unvan maliyetleri tablosu geçerli olursa o ay maaş güncellemesi uygulanmaz, tablodaki tutarlar kullanılır (bkz. <a href="#unvanlar">Unvanlar ve maliyetler</a>).</p>
      <h3>Diğer giderler</h3>
      <p>Makine, malzeme, seyahat, hizmet alımı gibi kalemler. Her kalem için bir <b>kategori</b> seçilir (açıklama isteğe bağlıdır), <b>fiyat tarihindeki</b> fiyat ve <b>alım ayı</b> girilir. Fiyat tarihinden alım ayına kadar yıllık fiyat artışı eklenir:</p>
      <p className="help-formula">teklife giren = fiyat × (1 + yıllık fiyat artışı)<sup>geçen ay ÷ 12</sup><br /><span className="muted small" style={{ fontWeight: 400 }}>geçen ay: fiyat tarihinden alım ayına kadar</span></p>
      <p>Örnek: fiyat 10.000 $, yıllık artış %30, alım fiyat tarihinden 6 ay sonra ise 10.000 × 1,3<sup>6/12</sup> ≈ <b>11.402 $</b>.</p>
      <h3>Teklif tutarı</h3>
      <p className="help-formula">maliyet = personel giderleri + diğer giderler<br />teklif tutarı = maliyet + maliyet × kurum payı + maliyet × tolerans</p>
      <p>Kurum payı ve tolerans maliyetin üzerine eklenir. Oranları kurumun varsayılanlarıyla başlar; bir projede farklı olması gerekiyorsa <a href="#varsayimlar">Varsayımlar</a>'da değiştirilir. Pazarlık senaryoları bu oranları değiştirmez. Grafiklerde personel ve her gider kategorisi ayrı renkle, <b>Yıllık</b> ya da <b>Altı aylık</b> dönemlere göre gösterilir.</p>
      <h3>USD ve TL</h3>
      <p>Tüm tutarlar USD'dir. Altındaki TL karşılığı Rev'in kuruyla hesaplanır. USD'ye geçmeden önce TL girilmiş eski unvan maliyetleri tablolarını kullanan Rev'lerde personel giderleri o Rev'in kuruyla USD'ye çevrilir; bu Rev'lerde kur değişirse personel gideri de değişir.</p>
    </>
  },
  {
    id: 'varsayimlar', title: 'Varsayımlar ve dönemler',
    body: <>
      <p>Her Rev'in kendi varsayımları vardır. Rev.0 kurumun varsayılan oranlarıyla başlar; sonraki Rev'ler önceki Rev'in varsayımlarını kopyalar (kur ise güncel varsayılan kurdur). Rev gönderilince dondurulur.</p>
      <ul>
        <li><b>Maaş güncellemeleri:</b> artış olan takvim ayına oran yazın; boş ayda artış olmaz. <b>Varsayılan oranlar</b> düğmesi kurumun varsayılanlarını getirir.</li>
        <li><b>Yıllık fiyat artışı</b> ve <b>fiyat tarihi:</b> diğer giderler için.</li>
        <li><b>Proje başlangıcı</b> ve <b>süre</b>. Süreyi kısaltırsanız personel satırlarının yeni süreyi aşan ayları hesaba girmez; satırlar kendiliğinden kısalmaz (Maliyet hesabında satırın altında "proje süresini aşan aylar sayılmaz" yazar). Yeni süreden sonra başlayan bir personel satırı ya da alım ayı süre dışında kalan bir gider varsa süre kaydedilmez; önce o satırları düzeltin. Ekibi yeni süreye orantılı yaymak için Pazarlık'taki süre ayarını kullanın.</li>
        <li><b>Kurum payı</b> ve <b>tolerans:</b> kurumun varsayılan oranlarıyla başlar. Bu projede farklı oran gerekiyorsa proje yöneticisi burada değiştirir.</li>
        <li><b>Döviz kuru:</b> TL karşılıklarını gösterir. Kur tarihi bilgi içindir.</li>
      </ul>
      <p><b>Varsayımlar ne kadar etkili?</b> bölümü, maaş artışı 1 puan ya da fiyat artışı 5 puan fazla olursa veya proje daha geç başlarsa teklifin ne kadar değişeceğini gösterir; teklif tutarını değiştirmez.</p>
    </>
  },
  {
    id: 'pazarlik', title: 'Pazarlık',
    body: <>
      <p>Müşteri indirim isterse <b>Müşterinin isteği</b> bölümünde istenen indirimi ya da hedef tutarı girin. Hedef, Rev'in teklif tutarından küçük olmalıdır. Senaryolar kurum payı ve toleransı değiştirmez; teklifi düşürmek için kapsamı, süreyi ya da giderleri değiştirin.</p>
      <p><b>Ne değiştirirsek ne olur?</b> bölümünde proje süresini, her satırın kişi sayısını ve <b>çalışma oranını</b> (Maliyet hesabındaki gibi %10–%100) ve diğer gider fiyatlarını deneyin; sağda yeni teklif ve hedefe kalan fark anında görünür.</p>
      <ul>
        <li>Bu ekrandaki tüm tutarlar müşterinin göreceği tutarlardır: maaş güncellemeleri, fiyat artışları, <b>kurum payı ve tolerans dahildir</b>. Bu yüzden bir birimin tutarı Maliyet hesabındakinden yüksek görünür.</li>
        <li>Süre ayarı ekibi yeni süreye <b>orantılı yayar</b>: herkesin başlangıç ayı ve süresi aynı oranda kayar. Varsayımlar'da süreyi kısaltmak ise yalnızca süreyi aşan ayları hesaptan çıkarır.</li>
      </ul>
      <p>Senaryolar Rev'i değiştirmez:</p>
      <ul>
        <li>Uygun olanı not ile <b>kaydedin</b>. Senaryonun adı değişikliklerden oluşur (örn. "20 ay · Yazılım 5 → 4 kişi"); kayıtlı senaryolar her açılışta güncel değerlerle yeniden hesaplanır.</li>
        <li>Beğendiğinizi taslak Rev'e <b>uygulayın</b>. Uygulanan senaryo listede adıyla ve <b>Rev.0'a uygulandı</b> etiketiyle kalır; değişiklik kaydına da ne değiştirdiği yazılır.</li>
        <li>Rev gönderilmişse senaryoyu uygulayamazsınız; <b>Bu senaryoyla Rev.1 aç</b> ile yeni Rev senaryoyla başlar.</li>
      </ul>
    </>
  },
  {
    id: 'teklif-belgesi', title: 'Teklif belgesi ve gönderme',
    body: <>
      <p><b>Teklif belgesi</b> sekmesinde belge ayarlarını (teklif no, geçerlilik, imzalayacak kişi, giriş paragrafı, belgede gösterilecekler) ve ödeme planını düzenleyin; önizleme kurumun standart şablonunu gösterir. Değişiklikler <b>Ayarları kaydet</b> ve <b>Ödeme planını kaydet</b> ile kaydedilir; kaydedilmemiş değişiklik varken belge oluşturulamaz ("Önce ayarları kaydedin"). <b>Teklif belgesini oluştur</b> Word belgesini hazırlar. Metni Word'de düzenleyebilirsiniz; son hâlini aynı sekmeden yükleyin. Tutarlar değişmemelidir.</p>
      <p>Ödeme planının yüzdeleri toplamı %100 olmalıdır. Rev.0'da sözleşmedeki ödeme maddesine göre girilir; sonraki Rev'lere kopyalanır.</p>
      <h3>Bizim sözleşmemiz</h3>
      <p>Müşterinin sözleşmesine yanıtımızdır. Müşterinin dosyasını Word'de <b>izlenen değişiklikler</b> açıkken düzenleyin ve <b>Rev özeti</b>ndeki <b>Bizim sözleşmemiz</b> kutusuna yükleyin (yalnızca .docx). Müşterinin bir sonraki dosyası bununla karşılaştırılır.</p>
      <h3>Teklife hazırlık</h3>
      <p>Rev özetindeki liste, gönderilmeden önce tamamlanması gerekenleri gösterir. Rev türüne göre:</p>
      <ul>
        <li>Müşterinin sözleşmesi (ya da şartnamesi) yüklendi; sözleşme değişmediyse müşterinin isteği yazıldı.</li>
        <li>Değişen maddeler değerlendirildi (Rev.1 ve sonrası, sözleşme geldiyse).</li>
        <li>Maliyet hesabı girildi.</li>
        <li>Yeni unvan maliyetleri kaydedildiyse karar verildi (yeni tutarlar ya da eski tutarlar).</li>
        <li>Bizim sözleşmemiz yüklendi (sözleşme geldiyse): Rev özetindeki Bizim sözleşmemiz kutusundan.</li>
        <li>Teklif belgesi güncel: belgedeki tutar teklif tutarıyla aynı.</li>
      </ul>
      <p>Hepsi tamamlanınca <b>Gönderildi olarak işaretle</b>'ye basın. Belgeleri müşteriye gönderdiğiniz <b>gönderim tarihini</b> seçin (bugün önerilir) ve <b>İşaretle ve dondur</b> ile onaylayın. Belgeleri müşteriye her zamanki yoldan siz gönderirsiniz; CostCast yalnızca kaydeder.</p>
    </>
  },
  {
    id: 'sonuc', title: 'Projeyi sonuçlandırma',
    body: <>
      <p>Proje sayfasında <b>Sonuçlandır</b>'a basın ve sonucu seçin:</p>
      <ul>
        <li><b>Kabul edildi:</b> kabul edilen teklif son gönderilen Rev'dir; önce Rev'i gönderildi olarak işaretleyin.</li>
        <li><b>Kaybedildi</b> ya da <b>İptal edildi:</b> nedeni (fiyat, kapsam, süre, rakip kurum seçildi, müşteri projeden vazgeçti, diğer) ve kısa bir açıklama girin. Nedenler Raporlar'da toplanır.</li>
      </ul>
      <p>Yanlış sonuç girildiyse proje sayfasında <b>Sonucu geri al</b>.</p>
    </>
  },
  {
    id: 'proje-sayfasi', title: 'Proje sayfası, notlar ve açık konular',
    body: <>
      <p><b>Proje sayfası</b> projenin özetidir: güncel ve ilk teklif, Rev geçmişi, proje yöneticileri ve proje bilgileri. Buradan son Rev'e geçer, son Rev gönderildiyse <b>Yeni Rev aç</b>'a basar ya da projeyi <a href="#sonuc">sonuçlandırırsınız</a>.</p>
      <ul>
        <li><b>Süre:</b> son Rev'in Varsayımlar'daki başlangıç ve süresidir. Proje açılırken girilen süreden farklıysa altında o da yazar.</li>
        <li><b>Proje yöneticileri:</b> bir projenin en fazla iki proje yöneticisi olur. İkisi de Rev açabilir, not ekleyebilir ve gönderildi olarak işaretleyebilir; her işlem yapanın adıyla kaydedilir. Proje yöneticisi kendini projeden çıkaramaz; takım lideri çıkarabilir.</li>
        <li><b>Son yanıt tarihi:</b> müşterinin teklifi beklediği tarih. Proje açılırken ve yeni Rev açılırken girilir; Ekip görünümünde her proje yöneticisinin sıradaki yanıt tarihi görünür.</li>
      </ul>
      <h3>Toplantı notları</h3>
      <p>Her Rev'in özetinde müşteriyle konuşulanları serbest metin olarak yazın. Notlar Rev gönderildikten sonra da eklenebilir. Kilit açma nedeni ve senaryoyla açılan Rev'ler de buraya otomatik not düşer.</p>
      <h3>Açık konular</h3>
      <p>Müşteriyle henüz çözülmemiş konuların listesidir. Rev özetindeki <b>Açık konular</b> kutusuna yazıp <b>Ekle</b>'ye basın; çözülünce işaretleyin. Liste projeye aittir: sonraki Rev'lerde de görünür, her konunun hangi Rev'de açıldığı yazar.</p>
      <h3>Azure DevOps bağlantısı</h3>
      <p>Kurumunuzda açıksa proje bir Azure DevOps projesine bağlanabilir: proje açılırken ya da sonra proje sayfasındaki <b>Azure DevOps projesi</b> kutusundan. Bağlı projede toplantı notları Azure DevOps'a <b>toplantı görevi</b> olarak yayımlanır (not eklerken kutuyu işaretli bırakın). Bağlı değilse notlar CostCast'te kalır, proje bağlanınca yayımlanır. Azure DevOps projelerinizin listelenmesi için <b>Hesabım</b> sayfasında (sağ üstteki adınız) <b>Azure DevOps anahtarı</b>nızın kayıtlı olması gerekir; sayfada nasıl alınacağı adım adım yazar.</p>
    </>
  },
  {
    id: 'unvanlar', title: 'Unvanlar ve maliyetler', who: 'Takım lideri, yönetici',
    body: <>
      <p>Her unvanın kişi başı aylık maliyeti (brüt maaş, işveren SGK ve işsizlik sigortası payı, yemek ve ulaşım gibi yan ödemeler) tablolar hâlinde tutulur; her tablo bir aydan itibaren geçerlidir. Kayıtlı tablo değiştirilemez; yeni tutarlar yeni bir tablo olarak kaydedilir.</p>
      <ul>
        <li>Sayfa bugün geçerli olan tabloyla açılır (<b>şu an geçerli</b>). Ondan önceki tablo ve ileri tarihli tablolar yanında düğme olarak durur; daha eskiler <b>Daha eski tablolar</b> listesindedir.</li>
        <li>Bir tutara tıklayın ya da <b>Yeni tutarlar gir</b>'e basın: son kayıttan yeni tablo hazırlanır. Değiştirdiğiniz tutarlar sarı görünür; <b>geçerlilik başlangıcını</b> seçip <b>Kaydet</b>'e basın ve açılan soruyu onaylayın.</li>
        <li><b>Dikkat, maaş güncellemesi ayları:</b> yeni tablo, geçerli olduğu ayda maaş güncellemesinin yerine geçer. Örneğin Temmuz'da %12 artış varken 1 Temmuz'dan geçerli bir tablo girerseniz Rev'lerde Temmuz artışı uygulanmaz, tablodaki tutarlar kullanılır. Yalnızca bir unvanı değiştirip diğerlerini olduğu gibi bırakırsanız, o unvanlar Temmuz artışını kaybeder ve teklifler düşer. Tabloyu o ayın artışını içeren tutarlarla girin. Ekran bu durumda uyarır; <b>Kaydet</b>'e basınca da her taslak Rev'in teklifinin yeni tutarlarla ne olacağını (düşenler önce) gösterir.</li>
        <li>Yeni tablo kaydedilince taslak Rev'lerde uyarı çıkar; teklif ekibi yeni tutarları kullanıp kullanmamaya karar verir. Gönderilmiş Rev'ler değişmez.</li>
        <li><b>Yeni unvan</b> eklendiğinde tutarı son tabloya eklenir ve tüm projelerde seçilebilir.</li>
        <li><b>Birimler</b> projelerde seçilebilen birimlerdir.</li>
        <li><b>Varsayılan maaş güncellemeleri</b> ve <b>varsayılan oranlar</b> (fiyat artışı, kurum payı, tolerans, kur) yeni açılan Rev'lerin başlangıç değerleridir.</li>
      </ul>
    </>
  },
  {
    id: 'raporlar', title: 'Ekip ve raporlar',
    body: <>
      <p><b>Raporlar</b> seçilen dönemde gönderilen teklifleri, kabul edilen ve kaybedilen projeleri, kayıp nedenlerini ve aylara göre dağılımı gösterir. <b>Projeler</b> tablosu proje ya da müşteri adına, duruma ve proje yöneticisine göre süzülebilir; <b>CSV indir</b> süzülen projeleri indirir. Tutarlar kurum payı ve tolerans dahil teklif tutarıdır; bir projenin değeri son gönderilen teklifidir. Henüz hiç gönderilmemiş projelerde proje listesinde taslak tutar "taslak" notuyla görünür; bu tutarlar toplamlara girmez. Proje yöneticileri yalnızca kendi projelerini görür.</p>
      <p><b>Ekip</b> (takım lideri ve yönetici) proje yöneticilerinin açık tekliflerini ve yaklaşan yanıt tarihlerini tek yerde gösterir. İki PM'in ortak yürüttüğü projeler her iki PM'de görünür, ekip toplamlarında bir kez sayılır.</p>
    </>
  },
  {
    id: 'yonetim', title: 'Kullanıcılar, gider kategorileri ve değişiklik kaydı', who: 'Yönetici',
    body: <>
      <ul>
        <li><b>Kullanıcılar:</b> CostCast'e yalnızca burada eklenen kişiler girebilir; kişiler kurum hesaplarıyla giriş yapar. Rolleri burada verilir. Yönetici kendi yetkisini kaldıramaz; en az bir aktif yönetici kalır. Pasif kullanıcı giriş yapamaz, geçmiş kayıtları korunur.</li>
        <li><b>Gider kategorileri:</b> diğer gider kalemlerinin kategorileri ve sırası (grafiklerdeki sıra). Kullanılan kategori silinemez; yeni kalemlerde çıkmaması için pasif yapılır. Ad değişikliği tüm Rev'lerde görünür.</li>
        <li><b>Değişiklik kaydı</b> (takım lideri ve yönetici): kim, ne zaman, ne yaptı. Kayıtlar değiştirilemez ve silinemez.</li>
      </ul>
    </>
  },
  {
    id: 'sozluk', title: 'Sözlük',
    body: <dl className="help-dl">
      <dt>Rev</dt><dd>Müşteriyle bir tur yazışma: gelen belge ve bizim teklifimiz. Rev.0 ilk tekliftir.</dd>
      <dt>Adam-ay</dt><dd>Bir kişinin tam zamanlı bir aylık işi. %50 çalışma oranıyla 12 ay = 6 adam-ay.</dd>
      <dt>Çalışma oranı</dt><dd>Kişinin zamanının bu projeye ayrılan payı.</dd>
      <dt>Unvan maliyetleri tablosu</dt><dd>Unvanların kişi başı aylık maliyetleri; bir aydan itibaren geçerlidir.</dd>
      <dt>Maaş güncellemesi</dt><dd>Belirli takvim aylarında tüm unvanların maliyetine uygulanan artış oranı.</dd>
      <dt>Fiyat tarihi</dt><dd>Diğer gider fiyatlarının alındığı ay; fiyat artışı bu aydan alım ayına kadar eklenir.</dd>
      <dt>Kurum payı</dt><dd>Maliyetin üzerine eklenen kurum payı oranı.</dd>
      <dt>Tolerans</dt><dd>Öngörülemeyen giderler için maliyetin üzerine eklenen oran.</dd>
      <dt>Bizim sözleşmemiz</dt><dd>Müşterinin sözleşmesinin, bizim değişikliklerimizle (Word'de izlenen değişiklikler) düzenlenmiş hâli. Müşterinin bir sonraki dosyası bununla karşılaştırılır.</dd>
      <dt>Dondurmak</dt><dd>Gönderilen Rev'in tutarlarını, varsayımlarını ve belgelerini değiştirilemez yapmak.</dd>
      <dt>Senaryo</dt><dd>Pazarlıkta denenen değişiklikler (süre, kişi sayısı, çalışma oranı, fiyat); Rev'i değiştirmez.</dd>
      <dt>Sıra bizde / Müşteride</dt><dd>Açık projenin durumu: son Rev taslaksa sıra bizde, gönderildiyse müşteride.</dd>
    </dl>
  },
  {
    id: 'sss', title: 'Sık sorulan sorular',
    body: <div className="stack" style={{ gap: 8 }}>
      <details><summary>Gönderdiğim Rev'de hata var, ne yapmalıyım?</summary><p>Daha yeni bir Rev açılmadıysa Rev özetinde <b>Kilidi aç</b>'a basın, nedenini yazın, düzeltip yeniden gönderildi olarak işaretleyin. Yeni Rev açıldıysa düzeltmeyi yeni Rev'de yapın.</p></details>
      <details><summary>Unvan maliyetleri değişti; taslak Rev'im ne olacak?</summary><p>Taslak Rev'de uyarı çıkar. Yeni tutarları kullanmayı ya da eski tutarlarla devam etmeyi seçersiniz; seçim Teklife hazırlık listesinde görünür. Gönderilmiş Rev'ler değişmez.</p></details>
      <details><summary>Teklif belgesi "Belgede eski tutar var" diyor.</summary><p>Belgeyi oluşturduktan sonra maliyet ya da varsayımlar değişti. Teklif belgesi sekmesinde belgeyi yeniden oluşturun.</p></details>
      <details><summary>"Henüz bilinmiyor" dediğim madde yüzünden gönderemiyorum.</summary><p>Bu seçenek geçicidir. Maddenin maliyeti ya da süreyi etkileyip etkilemediğine karar verip başka bir seçeneğe çevirin.</p></details>
      <details><summary>Proje yöneticisi olarak unvan tutarlarını değiştiremiyorum.</summary><p>Unvan maliyetlerini, birimleri ve varsayılan oranları takım liderleri ve yöneticiler değiştirir. Bir Rev'in kendi oranlarını (maaş güncellemeleri, fiyat artışı, kurum payı, tolerans, kur) ise o Rev'in Varsayımlar ve dönemler sekmesinden siz değiştirebilirsiniz.</p></details>
      <details><summary>Unvan tutarları arttı ama teklifim düştü.</summary><p>Yeni tablo, geçerli olduğu ayda maaş güncellemesinin yerine geçer. Tablo bir artış ayından (örn. Temmuz) geçerliyse ve tutarlar o ayın artışını içermiyorsa teklif düşer. Kayıtlı tablo değiştirilemez. Taslak Rev'de yeni tutarlar yerine eski tutarlarla devam etmeyi seçebilirsiniz; takım lideri, doğru tutarlarla daha ileri tarihli yeni bir tablo girebilir. Bkz. <a href="#unvanlar">Unvanlar ve maliyetler</a>.</p></details>
      <details><summary>Yeni Rev aç düğmesini bulamıyorum.</summary><p>Yeni Rev yalnızca son Rev gönderildi olarak işaretlendikten sonra açılabilir. Düğme proje sayfasının üstünde ve gönderilmiş son Rev'in özetinde görünür.</p></details>
      <details><summary>TL karşılıkları neden Rev'den Rev'e farklı kurla?</summary><p>Her Rev kendi kurunu saklar; gönderilince kur da dondurulur. Yeni açılan her Rev, o günkü varsayılan kurla başlar; taslak Rev'in kurunu Varsayımlar ve dönemler sekmesinden değiştirebilirsiniz.</p></details>
    </div>
  },
];

export function HelpPage() {
  const [q, setQ] = useState('');
  const refs = useRef<Record<string, HTMLElement | null>>({});
  const [matches, setMatches] = useState<string[] | null>(null);
  const { hash } = useLocation();

  // Search the rendered text of each section (what people read), ignoring Turkish case.
  useEffect(() => {
    const words = tr(q).split(/\s+/).filter(Boolean);
    if (words.length === 0) { setMatches(null); return; }
    setMatches(SECTIONS.filter((s) => { const t = tr(refs.current[s.id]?.textContent ?? ''); return words.every((w) => t.includes(w)); }).map((s) => s.id));
  }, [q]);

  // /yardim#maliyet opens at that section.
  useEffect(() => {
    if (!hash) return;
    const el = document.getElementById(hash.slice(1));
    if (el) setTimeout(() => el.scrollIntoView({ block: 'start' }), 0);
  }, [hash]);

  const shown = useMemo(() => (matches ? SECTIONS.filter((s) => matches.includes(s.id)) : SECTIONS), [matches]);

  return (
    <main className="page">
      <div className="head-row">
        <div className="stack" style={{ gap: 6 }}>
          <h1 className="h page-title">Yardım</h1>
          <p className="muted">CostCast'te teklif nasıl hazırlanır, maliyet nasıl hesaplanır, kim neyi yapar.</p>
        </div>
        <label className="search">
          <span className="sr">Yardımda ara</span>
          <input type="search" placeholder="Yardımda ara… (örn. kurum payı)" value={q} onChange={(e) => setQ(e.target.value)} />
        </label>
      </div>

      <div className="cols">
        <nav aria-label="İçindekiler" className="card pad help-toc">
          <span className="lbl">İçindekiler</span>
          <ol>
            {SECTIONS.map((s) => (
              <li key={s.id} className={matches && !matches.includes(s.id) ? 'dim' : ''}><a href={'#' + s.id}>{s.title}</a></li>
            ))}
          </ol>
        </nav>

        <div className="stack" style={{ flex: '999 1 620px', minWidth: 0, gap: 16 }}>
          {matches && <p role="status" className="muted small" style={{ margin: 0 }}>{matches.length === 0 ? `"${q}" için sonuç yok. Başka bir kelime deneyin.` : `"${q}" için ${matches.length} bölüm.`}</p>}
          {SECTIONS.map((s) => (
            <section key={s.id} id={s.id} ref={(el) => { refs.current[s.id] = el; }} className="card pad help-sec" aria-labelledby={s.id + '-h'} hidden={!shown.includes(s)}>
              <h2 id={s.id + '-h'} className="h side-title">{s.title}{s.who && <span className="tag">{s.who}</span>}</h2>
              {s.body}
            </section>
          ))}
        </div>
      </div>
    </main>
  );
}
