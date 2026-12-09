import { useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation } from 'react-router-dom';

/*
 * Yardım: how to do things in CostCast, for project managers, team leads and admins. One page with a contents list,
 * a search that narrows the sections, and an anchor per section (/yardim#maliyet) that the "i" boxes link to.
 * Each section: what it is for in one sentence, the steps, then what to know. The texts describe the rules the code
 * applies (RevService, CostEngine, ProjectService); keep them in step.
 */

interface Section { id: string; title: string; who?: string; body: ReactNode }

const tr = (s: string) => s.toLocaleLowerCase('tr-TR');

/** A short tip or warning box inside a section. */
const Tip = ({ children }: { children: ReactNode }) => <p className="help-tip"><b>İpucu: </b>{children}</p>;
const Warn = ({ children }: { children: ReactNode }) => <p className="help-warn"><b>Dikkat: </b>{children}</p>;

const SECTIONS: Section[] = [
  {
    id: 'baslarken', title: 'Başlarken',
    body: <>
      <p className="help-lead">CostCast, müşteriye vereceğiniz teklifin maliyetini hesaplar ve müşteriyle yaptığınız her yazışma turunu düzenli tutar.</p>
      <h3>Temel fikir: Rev</h3>
      <p>Müşteriyle her yazışma turuna <b>Rev</b> denir. İlk teklifiniz <b>Rev.0</b>'dır. Müşteri sözleşmede değişiklik ya da indirim isterse yeni bir Rev açarsınız: Rev.1, Rev.2… Her Rev'de o turun müşteri belgesi, maliyet hesabı ve sizin teklif belgeniz bir arada durur. "O zaman ne teklif etmiştik?" sorusunun yanıtını her zaman bulursunuz.</p>
      <h3>Ekranda bilmeniz gerekenler</h3>
      <ul>
        <li>Tutarlar <b>USD</b>'dir. Altında küçük yazan TL karşılığı yalnızca bilgi içindir.</li>
        <li>Kırmızı <b>*</b> olan alanları doldurmanız gerekir; diğerleri isteğe bağlıdır.</li>
        <li>Başlıkların yanındaki <b>i</b> simgesine tıklayınca kısa bir açıklama ve bu sayfaya bağlantı açılır.</li>
        <li>Değişiklikler siz <b>Kaydet</b>'e basana kadar kaydedilmez. Kaydetmeden sayfadan çıkmak isterseniz CostCast önce sorar. Sayfa yanlışlıkla kapanırsa, yeniden açtığınızda <b>Geri yükle</b>'ye basıp kaldığınız yerden devam edersiniz.</li>
        <li>Koyu tema için üst çubuktaki ay/güneş düğmesini kullanın. CostCast normalde bilgisayarınızın açık/koyu ayarına uyar; <Link to="/hesabim">Hesabım › Görünüm</Link>'den yeniden ona bağlayabilirsiniz.</li>
      </ul>
      <h3>Kim ne yapar?</h3>
      <table className="tbl help-tbl">
        <thead><tr><th>Rol</th><th>Ne yapar?</th></tr></thead>
        <tbody>
          <tr><td><b>Proje yöneticisi</b></td><td>Proje açar; projelerinde maliyeti girer, pazarlık eder, teklif belgesini hazırlar ve gönderir. Yalnızca kendi projelerini (ve ortak yürüttüklerini) görür.</td></tr>
          <tr><td><b>Takım lideri</b></td><td>Tüm projeleri, <b>Ekip</b> görünümünü ve <b>Değişiklik kaydı</b>nı görür. Unvan maliyetlerini, birimleri ve varsayılan oranları günceller.</td></tr>
          <tr><td><b>Yönetici</b></td><td>Takım liderinin yaptıklarına ek olarak kullanıcıları ve gider kategorilerini yönetir.</td></tr>
        </tbody>
      </table>
      <p>Bir kişinin birden fazla rolü olabilir. Rolünüz yanlışsa sistem yöneticinize başvurun.</p>
    </>
  },
  {
    id: 'surec', title: 'Teklif hazırlamak: adım adım',
    body: <>
      <p className="help-lead">Müşteriden talep geldiği andan teklifi gönderdiğiniz ana kadar izleyeceğiniz yol. Her adımın ayrıntısı kendi bölümünde.</p>
      <ol className="help-steps">
        <li><b>Projeyi açın.</b> <Link to="/projeler/yeni">Projeler › + Yeni proje</Link>'ye gidin. Proje adını, müşteriyi, başlangıcı, süreyi, proje yöneticisini ve çalışacak birimleri girin; müşteriden sözleşme taslağı mı şartname mi geldiğini seçin. Proje, ilk teklifiniz olan Rev.0 ile açılır.</li>
        <li><b>Müşterinin dosyasını yükleyin.</b> Rev özetindeki <b>Müşterinin sözleşmesi</b> kutusuna Word dosyasını (.docx) yükleyin. Rev.1'den itibaren CostCast neyin değiştiğini sizin için bulur (<a href="#maddeler">sözleşmedeki değişiklikler</a>).</li>
        <li><b>Maliyeti girin.</b> <a href="#maliyet">Maliyet hesabı</a> sekmesinde her birimde kimin ne kadar süre çalışacağını, ayrıca cihaz, malzeme, seyahat gibi diğer giderleri girin. <b>Değişiklikleri kaydet</b>'e basın.</li>
        <li><b>Varsayımlara göz atın.</b> Maaş artışları, fiyat artışı, kurum payı, tolerans ve kur <a href="#varsayimlar">Varsayımlar ve dönemler</a> sekmesindedir. Çoğu projede kurumun değerleri yeterlidir.</li>
        <li><b>Müşteri indirim isterse pazarlık edin.</b> <a href="#pazarlik">Pazarlık</a> sekmesinde süreyi, kişi sayılarını ya da giderleri değiştirip teklifin ne olacağını görün.</li>
        <li><b>Sözleşmeye yanıtınızı yükleyin.</b> Müşterinin dosyasını Word'de <b>Değişiklikleri İzle</b> açıkken düzenleyin ve Rev özetindeki <b>Bizim sözleşmemiz</b> kutusuna yükleyin.</li>
        <li><b>Teklif belgesini oluşturun.</b> <a href="#teklif-belgesi">Teklif belgesi</a> sekmesinde ayarları ve ödeme planını kontrol edip <b>Teklif belgesini oluştur</b>'a basın.</li>
        <li><b>Gönderin ve işaretleyin.</b> Belgeleri müşteriye her zamanki yoldan siz gönderin. Sonra Rev özetinde <b>Gönderildi olarak işaretle</b>'ye basın. Rev bu andan sonra değişmez.</li>
        <li><b>Yanıtı bekleyin.</b> Müşteri yeni bir sözleşme ya da fiyat isterse <a href="#revler">yeni Rev açın</a>; iş sonuçlanınca <a href="#sonuc">projeyi sonuçlandırın</a>.</li>
      </ol>
      <Tip>Rev özetindeki <b>Teklife hazırlık</b> listesi, göndermeden önce neyin eksik olduğunu gösterir. Eksik adımın adına tıklayınca ilgili yere gidersiniz.</Tip>
    </>
  },
  {
    id: 'revler', title: "Yeni Rev açmak, kilit ve karşılaştırma",
    body: <>
      <p className="help-lead">Müşteri her yeni istekte bulunduğunda yeni bir Rev açarsınız. Böylece her turun teklifi ayrı ayrı saklanır.</p>
      <h3>Yeni Rev açmak</h3>
      <ol>
        <li>Son Rev'i <b>gönderildi</b> olarak işaretlediğinizden emin olun; yeni Rev ancak ondan sonra açılır.</li>
        <li>Proje sayfasında ya da Rev özetinde <b>Yeni Rev aç</b>'a basın.</li>
        <li>Nedenini seçin:
          <ul>
            <li><b>Müşteriden yeni sözleşme geldi:</b> Word dosyasını yeni Rev'de yüklersiniz; değişen maddeler listelenir.</li>
            <li><b>Sözleşme değişmedi:</b> müşteri toplantıda indirim, farklı süre ya da kapsam istedi. Ne istediğini kısaca yazın; Rev geçmişinde bu yazı görünür.</li>
          </ul>
        </li>
        <li><b>Hangi Rev'den kopyalansın?</b> alanında genelde son gönderilen Rev seçilidir. Müşteri daha eski bir teklife dönmek isterse onu seçin.</li>
      </ol>
      <p>Yeni Rev, seçtiğiniz Rev'in kopyasıyla başlar: personel, giderler, varsayımlar ve ödeme planı aynen gelir; yalnızca değişenleri düzeltirsiniz. Döviz kuru günün varsayılan kurudur.</p>
      <Tip>Arada kurumun unvan maliyetleri güncellendiyse, yeni Rev'in güncel tutarlarla mı yoksa önceki teklifin tutarlarıyla mı hesaplanacağı sorulur.</Tip>
      <h3>Taslak ve gönderilmiş Rev</h3>
      <p><b>Taslak</b> Rev'i istediğiniz kadar değiştirebilirsiniz. <b>Gönderildi</b> olarak işaretlediğinizde Rev dondurulur: tutarlar, varsayımlar ve belgeler artık değişmez. Müşteriye ne gönderdiğiniz böylece kayıt altında kalır. Not ve açık konu eklemeye devam edebilirsiniz.</p>
      <h3>Gönderdikten sonra hata fark ederseniz</h3>
      <p>Rev özetinde <b>Kilidi aç</b>'a basın ve nedenini yazın; düzeltip yeniden gönderildi olarak işaretleyin. Neden notlara ve değişiklik kaydına yazılır. Bu yalnızca son Rev için ve proje sonuçlanmadıysa yapılabilir; daha yeni bir Rev açtıysanız düzeltmeyi yeni Rev'de yapın.</p>
      <h3>Yanlışlıkla açılan Rev'i silmek</h3>
      <p>En son Rev taslaksa (ve Rev.0 değilse) Rev özetindeki <b>Bu Rev'i sil</b> ile silebilirsiniz; örneğin yanlışlıkla açtıysanız ya da müşteri isteğinden vazgeçtiyse. Proje, gönderilmiş bir önceki Rev'e döner; bu Rev'de açılan açık konular oraya taşınır. Silinen Rev geri getirilemez ama değişiklik kaydında kalır.</p>
      <h3>İki Rev'i karşılaştırmak</h3>
      <p>Rev başlığındaki <b>… ile karşılaştır</b> düğmesi iki Rev'i yan yana koyar: teklif farkının hangi kalemlerden geldiğini, değişen maliyet kalemlerini ve sözleşme farklarını görürsünüz. Müşterinin "fiyat neden değişti?" sorusunu yanıtlarken işinize yarar.</p>
    </>
  },
  {
    id: 'maddeler', title: 'Sözleşmedeki değişiklikler',
    body: <>
      <p className="help-lead">Rev.1'den itibaren müşterinin yeni sözleşmesini yüklediğinizde CostCast maddeleri sizin son gönderdiğiniz sözleşmeyle karşılaştırır ve yalnızca değişenleri listeler. Müşterinin neyi değiştirdiğini satır satır aramanız gerekmez.</p>
      <h3>Ne yapmanız gerekir?</h3>
      <ol>
        <li>Rev özetindeki <b>Değişen maddeler</b> listesinde maddeleri tek tek açın; önceki ve yeni metin yan yana görünür.</li>
        <li>Her madde için şu soruyu yanıtlayın: <b>Maliyeti ya da süreyi etkiliyor mu?</b> Seçenekler: Maliyet, Süre, Maliyet ve süre, Etkilemiyor, Henüz bilinmiyor.</li>
        <li>Maliyeti ya da süreyi etkiliyorsa Maliyet hesabında ilgili satırı güncelleyin.</li>
      </ol>
      <Warn><b>Henüz bilinmiyor</b> geçici bir yanıttır. Rev'i göndermeden önce başka bir seçeneğe çevirmeniz gerekir.</Warn>
      <h3>Bilmeniz gerekenler</h3>
      <ul>
        <li>Her madde <b>Değişti</b>, <b>Yeni madde</b> ya da <b>Çıkarıldı</b> etiketiyle gelir.</li>
        <li>Önceki Rev'de sizin sözleşmeniz yüklenmediyse karşılaştırma müşterinin önceki dosyasıyla yapılır; ekranda hangisiyle karşılaştırıldığı yazar.</li>
        <li>CostCast'in bulamadığı bir değişikliği <b>+ Maddeyi elle ekle</b> ile ekleyebilirsiniz.</li>
      </ul>
    </>
  },
  {
    id: 'maliyet', title: 'Maliyet nasıl hesaplanır?',
    body: <>
      <p className="help-lead">Maliyet hesabı sekmesine girdikleriniz teklif tutarına aşağıdaki gibi dönüşür. Hesap otomatiktir; bu bölüm sonucun nereden geldiğini anlamanız için.</p>
      <h3>Personel</h3>
      <p>Her satırda bir unvan, kişi sayısı, başlangıç ayı, süre ve çalışma oranı vardır. Kişinin çalıştığı her ay için:</p>
      <p className="help-formula">aylık gider = kişi sayısı × çalışma oranı × unvanın o aydaki aylık maliyeti</p>
      <p>Örneğin 2 Uzman Araştırmacı %50 çalışıyorsa ve aylık maliyet 3.000 $ ise o ayın gideri 2 × 0,5 × 3.000 = <b>3.000 $</b> olur.</p>
      <p>Unvanın aylık maliyeti <a href="#unvanlar">Unvanlar ve Maliyetler</a> sayfasından gelir. Maaş güncellemesi olan aylarda (örneğin her Ocak ve Temmuz %12) kendiliğinden artar. Bu artışlar takvim ayına bağlıdır; proje ne zaman başlarsa başlasın aynı aylarda olur. Proje süresini aşan aylar hesaba girmez.</p>
      <h3>Diğer giderler</h3>
      <p>Cihaz, malzeme, seyahat, hizmet alımı gibi kalemlerdir. Her kalem için kategoriyi, bugünkü (fiyat tarihindeki) fiyatı ve satın alınacağı ayı girersiniz. Satın alma ileride olacaksa aradaki fiyat artışı eklenir:</p>
      <p className="help-formula">teklife giren = fiyat × (1 + yıllık fiyat artışı)<sup>geçen ay ÷ 12</sup></p>
      <p>Örneğin bugün 10.000 $ olan bir cihaz 6 ay sonra alınacaksa ve yıllık artış %30 ise teklife 10.000 × 1,3<sup>6/12</sup> ≈ <b>11.402 $</b> girer.</p>
      <h3>Teklif tutarı</h3>
      <p className="help-formula">maliyet = personel + diğer giderler<br />teklif tutarı = maliyet + kurum payı + tolerans</p>
      <p>Kurum payı ve tolerans, maliyetin yüzdesi olarak üzerine eklenir. Oranları <a href="#varsayimlar">Varsayımlar</a>'da görürsünüz.</p>
      <Tip>Maliyet hesabında bir şey değiştirdiğinizde ekranın altında teklifin nasıl değişeceği görünür; kaydetmeden önce kontrol edebilirsiniz.</Tip>
      <p className="muted small">USD'ye geçmeden önce TL girilmiş eski unvan tablolarını kullanan Rev'lerde personel gideri o Rev'in kuruyla USD'ye çevrilir; bu Rev'lerde kur değişirse personel gideri de değişir.</p>
    </>
  },
  {
    id: 'varsayimlar', title: 'Varsayımlar ve dönemler',
    body: <>
      <p className="help-lead">Teklifteki artışların (maaş, fiyat) ve eklerin (kurum payı, tolerans) dayandığı değerler. Çoğu projede değiştirmeniz gerekmez.</p>
      <p>Her Rev kendi varsayımlarını taşır ve Rev gönderilince bunlar da dondurulur. İlk Rev kurumun varsayılan değerleriyle başlar, sonraki Rev'ler önceki Rev'in değerlerini alır. Kur ise her yeni Rev'de günün varsayılan kuruyla başlar.</p>
      <h3>Neleri değiştirebilirsiniz?</h3>
      <dl className="help-dl">
        <dt>Maaş güncellemeleri</dt><dd>Artış olan aylara oranı yazın; boş ay artışsızdır. <b>Varsayılan oranlar</b> düğmesi kurumun değerlerini geri getirir.</dd>
        <dt>Fiyat artışı ve fiyat tarihi</dt><dd>Diğer giderlerin fiyatlarını hangi ayın fiyatı olarak girdiğiniz ve satın alma ayına kadar yılda ne kadar artacağı.</dd>
        <dt>Proje başlangıcı ve süre</dt><dd>Projenin takvimi. Başlangıç değişince maaş artışları yine aynı takvim aylarında olur.</dd>
        <dt>Kurum payı ve tolerans</dt><dd>Kurumun oranlarıyla başlar; bu projede farklı olması gerekiyorsa değiştirin.</dd>
        <dt>Döviz kuru</dt><dd>Yalnızca TL karşılıklarını etkiler. Kur tarihi bilgi içindir.</dd>
      </dl>
      <Warn>Süreyi kısaltırsanız yeni sürenin dışında kalan aylar hesaptan çıkar ama satırlar kendiliğinden kısalmaz. Yeni süreden sonra başlayan bir personel satırı ya da satın alma varsa süre kaydedilmez; önce o satırları Maliyet hesabında düzeltin. Tüm ekibi yeni süreye orantılı sığdırmak istiyorsanız <a href="#pazarlik">Pazarlık</a>'taki süre ayarını kullanın.</Warn>
      <h3>Varsayımlar ne kadar etkili?</h3>
      <p>Bu bölüm, maaşlar 1 puan fazla artarsa, fiyatlar 5 puan fazla artarsa ya da proje birkaç ay geç başlarsa teklifin ne kadar değişeceğini gösterir. Teklifi değiştirmez; riskleri görmeniz içindir.</p>
    </>
  },
  {
    id: 'pazarlik', title: 'Müşteri indirim isterse: Pazarlık',
    body: <>
      <p className="help-lead">Pazarlık sekmesi, teklifi değiştirmeden "şunu yaparsak fiyat ne olur?" sorusunu denemenizi sağlar.</p>
      <h3>Nasıl kullanılır?</h3>
      <ol>
        <li><b>Müşterinin isteği</b> bölümüne istenen indirimi (%) ya da hedef tutarı yazın. Hedef, mevcut teklifinizden düşük olmalıdır.</li>
        <li><b>Ne değiştirirsek ne olur?</b> bölümünde deneyin: proje süresi, her satırın kişi sayısı ve çalışma oranı, diğer gider fiyatları. Sağda yeni teklif, hedefe kalan fark ve efor değişimi anında görünür.</li>
        <li>Uygun bir seçeneği notuyla kaydedin (örn. "Müşteri 10 Aralık toplantısında sordu"). Birkaç seçeneği kaydedip karşılaştırabilirsiniz.</li>
        <li>Karar verdiğiniz senaryoyu taslak Rev'e <b>uygulayın</b>: değişiklikler Maliyet hesabına ve Varsayımlar'a aktarılır. Rev zaten gönderildiyse <b>Bu senaryoyla Rev aç</b> ile yeni Rev'i bu senaryoyla başlatın.</li>
      </ol>
      <h3>Bilmeniz gerekenler</h3>
      <ul>
        <li>Buradaki tutarlar müşterinin göreceği tutarlardır; kurum payı ve tolerans dahildir. Bu yüzden Maliyet hesabındakinden yüksek görünür.</li>
        <li>Kurum payı ve tolerans senaryoyla değişmez; fiyatı kapsam, süre ya da giderle düşürürsünüz.</li>
        <li>Süre ayarı tüm ekibi yeni süreye orantılı yayar: herkesin başlangıcı ve süresi aynı oranda kayar. Varsayımlar'daki süre alanından farkı budur.</li>
        <li>Uygulanan senaryo listede kendi adıyla ve <b>Rev'e uygulandı</b> etiketiyle kalır.</li>
      </ul>
    </>
  },
  {
    id: 'teklif-belgesi', title: 'Teklif belgesini hazırlamak ve göndermek',
    body: <>
      <p className="help-lead">Müşteriye gidecek teklif yazısını CostCast kurumun şablonuyla hazırlar; siz kontrol edip gönderirsiniz.</p>
      <h3>Teklif belgesini hazırlamak</h3>
      <ol>
        <li><b>Teklif belgesi</b> sekmesinde belge ayarlarını kontrol edin: geçerlilik süresi, imzalayacak kişi, giriş paragrafı ve belgede neyin gösterileceği. Değiştirdiyseniz <b>Ayarları kaydet</b>'e basın.</li>
        <li>Ödeme planını girin; yüzdelerin toplamı %100 olmalı. Rev.0'da sözleşmedeki ödeme maddesine göre girersiniz, sonraki Rev'lere kopyalanır.</li>
        <li><b>Teklif belgesini oluştur</b>'a basın; Word dosyası hazırlanır. Sağdaki önizleme belgenin nasıl görüneceğini gösterir.</li>
        <li>Metni Word'de düzenlemek isterseniz düzenleyip son hâlini aynı sekmeden yükleyin. Tutarları değiştirmeyin.</li>
      </ol>
      <Tip>Belgeyi oluşturduktan sonra maliyet değişirse CostCast "belgede eski tutar var" der. Belgeyi yeniden oluşturmanız yeterli.</Tip>
      <h3>Bizim sözleşmemiz</h3>
      <p>Müşterinin sözleşmesine yanıtınızdır. Müşterinin Word dosyasını <b>Değişiklikleri İzle</b> açıkken düzenleyin ve Rev özetindeki <b>Bizim sözleşmemiz</b> kutusuna yükleyin (.docx). Müşterinin bir sonraki dosyası bununla karşılaştırılır.</p>
      <h3>Göndermek</h3>
      <p>Rev özetindeki <b>Teklife hazırlık</b> listesi, göndermeden önce tamamlanması gerekenleri gösterir:</p>
      <ul>
        <li>Müşterinin sözleşmesi (ya da şartnamesi) yüklendi; sözleşme değişmediyse müşterinin isteği yazıldı.</li>
        <li>Değişen maddelerin her biri değerlendirildi (Rev.1'den itibaren sözleşme geldiyse; Rev.0'da elle madde eklendiyse onlar da).</li>
        <li>Maliyet hesabı girildi.</li>
        <li>Unvan maliyetleri güncellendiyse yeni tutarlara geçilip geçilmeyeceğine karar verildi.</li>
        <li>Bizim sözleşmemiz yüklendi (sözleşme geldiyse).</li>
        <li>Teklif belgesi güncel: belgedeki tutar teklif tutarıyla aynı.</li>
      </ul>
      <p>Hepsi tamamsa belgeleri müşteriye her zamanki yoldan gönderin. Sonra <b>Gönderildi olarak işaretle</b>'ye basın, gönderdiğiniz tarihi seçin ve <b>İşaretle ve dondur</b> ile onaylayın. CostCast belge göndermez, yalnızca kaydeder.</p>
    </>
  },
  {
    id: 'sonuc', title: 'Projeyi sonuçlandırmak',
    body: <>
      <p className="help-lead">Müşteri kararını verdiğinde projeyi sonuçlandırın. Proje böylece açık işler listesinden çıkar ve raporlara doğru yansır.</p>
      <ol>
        <li>Proje sayfasında <b>Sonuçlandır</b>'a basın.</li>
        <li>Sonucu seçin: <b>Kabul edildi</b>, <b>Kaybedildi</b> ya da <b>İptal edildi</b>.</li>
        <li>Kaybedildi ya da iptal edildiyse nedenini seçin ve kısa bir açıklama yazın (örn. "rakip teklif %18 daha düşüktü"). Bu nedenler Raporlar'da toplanır.</li>
      </ol>
      <p>Proje yanlışlıkla açıldıysa ve müşteriye henüz hiçbir teklif gönderilmediyse proje sayfasındaki <b>Proje bilgileri</b> kutusunda <b>Projeyi sil</b>'e basın. Teklif gönderilmiş projeler silinmez; yürümeyen bir proje için <b>İptal edildi</b> sonucunu seçin, böylece raporlarda görünür.</p>
      <Tip>Kabul edilen teklif son gönderilen Rev'dir; önce Rev'i gönderildi olarak işaretleyin. Yanlış sonuç girdiyseniz proje sayfasında <b>Sonucu geri al</b>'a basın.</Tip>
    </>
  },
  {
    id: 'proje-sayfasi', title: 'Proje sayfası',
    body: <>
      <p className="help-lead">Projenin tek sayfalık özeti: güncel ve ilk teklif, Rev geçmişi, proje yöneticileri ve proje bilgileri.</p>
      <ul>
        <li>Son Rev'e buradan geçersiniz. Son Rev gönderildiyse <b>Yeni Rev aç</b> burada da görünür.</li>
        <li><b>Süre:</b> son Rev'in varsayımlarındaki başlangıç ve süre. Proje açılırken girilenden farklıysa o da yazar.</li>
        <li><b>Proje yöneticileri:</b> bir projenin en fazla iki proje yöneticisi olur. İkisi de aynı işleri yapabilir; her işlem yapanın adıyla kaydedilir. Proje yöneticisi kendini projeden çıkaramaz, takım lideri çıkarabilir.</li>
        <li><b>Son yanıt tarihi:</b> müşterinin teklif beklediği tarih. Ekip görünümünde yaklaşan tarihler listelenir. Taslak Rev'in başlığındaki <b>Değiştir</b> ile güncellenir.</li>
        <li><b>Proje adı ve müşteri:</b> yazım hatası ya da müşterinin unvanı değiştiyse <b>Proje bilgileri</b> kutusundaki <b>Proje adını ya da müşteriyi düzelt</b> ile düzeltin.</li>
        <li><b>Açık konular:</b> projede henüz çözülmemiş konular burada da listelenir.</li>
      </ul>
      <h3>Azure DevOps bağlantısı</h3>
      <p>Kurumunuzda açıksa projeyi bir Azure DevOps projesine bağlayabilirsiniz: proje açılırken ya da sonra proje sayfasındaki <b>Azure DevOps projesi</b> kutusundan. Bağlı projede toplantı notları Azure DevOps'a <b>toplantı görevi</b> olarak da yayımlanır. Projelerinizin listelenmesi için <Link to="/hesabim">Hesabım</Link> sayfasında Azure DevOps anahtarınızın kayıtlı olması gerekir; nasıl alınacağı orada adım adım yazar.</p>
    </>
  },
  {
    id: 'notlar', title: 'Toplantı notları ve açık konular',
    body: <>
      <p className="help-lead">Rev özetinin altındaki bu iki kutu, müşteriyle süren konuşmayı kayıt altında tutmanız içindir.</p>
      <h3>Toplantı notları</h3>
      <p>Müşteriyle her görüşmeden sonra ne konuşulduğunu ve ne kararlaştırıldığını yazıp <b>Notu ekle</b>'ye basın. Notlar Rev'e aittir ve Rev gönderildikten sonra da eklenebilir. Böylece "bu indirimi neden vermiştik?" sorusunun yanıtı hep teklifin yanında durur. Notu yazan kişi ya da bir takım lideri <b>Düzelt</b> ve <b>Sil</b> ile değiştirebilir; düzeltilen notta "düzenlendi" yazar. Kilit açma nedeni gibi bazı notları CostCast kendisi ekler. Proje Azure DevOps'a bağlıysa not orada toplantı görevi olarak da yayımlanabilir.</p>
      <h3>Açık konular</h3>
      <p>Müşteriyle henüz netleşmemiş, takip etmeniz gereken konuların yapılacaklar listesidir. Örneğin:</p>
      <ul>
        <li>"Madde 9.3 için müşteriden yazılı onay bekleniyor"</li>
        <li>"Saha testinin yeri müşteriye sorulacak"</li>
        <li>"Ödeme planındaki %40'lık dilim için finans görüşü alınacak"</li>
      </ul>
      <ol>
        <li>Rev özetindeki <b>Açık konular</b> kutusuna konuyu yazıp <b>Ekle</b>'ye basın.</li>
        <li>Konu bir sözleşme maddesiyle ilgiliyse <b>Madde</b> listesinden seçin ya da maddenin altındaki <b>Açık konu ekle</b>'ye basın; konu o maddeye bağlanır.</li>
        <li>Konu çözülünce yanındaki kutuyu işaretleyin; üstü çizilir. Yanlış yazdıysanız <b>Düzelt</b>, gereksizse <b>Sil</b>.</li>
      </ol>
      <p>Liste projeye aittir: bir Rev'de açtığınız konu sonraki Rev'lerde ve proje sayfasında da görünür, yanında hangi Rev'de açıldığı yazar. Rev'i gönderirken açık konu varsa hatırlatılır. Rev gönderildikten sonra da konu ekleyip kapatabilirsiniz.</p>
      <Tip>Açık konular teklif tutarını ve göndermeyi etkilemez; yalnızca hatırlatma içindir. Müşteriye bir sonraki görüşmede sorulacakları burada toplayabilirsiniz.</Tip>
    </>
  },
  {
    id: 'unvanlar', title: 'Unvan maliyetlerini güncellemek', who: 'Takım lideri, yönetici',
    body: <>
      <p className="help-lead">Her unvan için bir kişinin kuruma aylık toplam maliyeti burada tutulur: brüt maaş, işveren SGK ve işsizlik payı, yemek ve ulaşım gibi yan ödemeler. Rev'lerin personel giderleri bu tutarlardan hesaplanır.</p>
      <h3>Tablolar</h3>
      <p>Tutarlar tablolar hâlinde saklanır; her tablo bir aydan itibaren geçerlidir. Sayfa bugün geçerli tabloyla açılır. İleri tarihli tablolar ve bir önceki tablo yanında düğme olarak durur, daha eskiler <b>Daha eski tablolar</b> listesindedir. Kayıtlı tablo değiştirilemez; yeni tutarlar yeni bir tablo olarak kaydedilir.</p>
      <h3>Yeni tutarlar girmek</h3>
      <ol>
        <li><b>Yeni tutarlar gir</b>'e basın (ya da bir tutara tıklayın); son tablonun kopyası açılır.</li>
        <li>Değişen tutarları yazın; değiştirdikleriniz sarı görünür.</li>
        <li><b>Geçerlilik başlangıcını</b> seçip <b>Kaydet</b>'e basın.</li>
        <li>Açılan soruda taslak Rev'lerin teklifinin yeni tutarlarla nasıl değişeceğini kontrol edip onaylayın.</li>
      </ol>
      <Warn>Yeni tablo, geçerli olduğu ayda o ayın maaş artışının yerine geçer. Örneğin Temmuz'da %12 artış varken 1 Temmuz'dan geçerli bir tablo girerseniz Temmuz artışı uygulanmaz. Yalnızca bir unvanı değiştirip diğerlerini olduğu gibi bırakırsanız o unvanlar artışı kaybeder ve teklifler düşer. Tabloyu o ayın artışını içeren tutarlarla girin; ekran sizi uyarır.</Warn>
      <p>Kaydettiğinizde taslak Rev'lerde bir uyarı çıkar; proje yöneticisi yeni tutarlara geçip geçmemeye karar verir. Gönderilmiş Rev'ler etkilenmez.</p>
      <h3>Diğer ayarlar</h3>
      <ul>
        <li><b>Yeni unvan:</b> tutarı tüm tablolara eklenir ve tüm projelerde seçilebilir olur. Unvanın adını <b>Adını düzelt</b> ile değiştirebilir, hiçbir Rev'de kullanılmayan sonradan eklenmiş unvanı silebilirsiniz.</li>
        <li><b>Yanlış kaydedilen tablo:</b> son tabloyu gösterirken <b>Bu tabloyu sil</b>'e basın. Tabloyu kullanan bir Rev varsa silinmez; taslak Rev'lerde önce <b>Önceki tutarlara dön</b>'ü seçin.</li>
        <li><b>Birimler:</b> projelerde seçilebilen ekipler. <b>Adları düzelt ya da sil</b> ile adı düzeltilir; hiçbir projede kullanılmayan birim silinebilir.</li>
        <li><b>Varsayılan maaş güncellemeleri</b> ve <b>varsayılan oranlar</b>: yeni açılan Rev'lerin başlangıç değerleri. Mevcut Rev'leri değiştirmez.</li>
      </ul>
    </>
  },
  {
    id: 'raporlar', title: 'Raporlar ve Ekip',
    body: <>
      <p className="help-lead"><b>Raporlar</b> seçtiğiniz dönemde kaç teklif gönderildiğini, kaçının kabul edildiğini ya da kaybedildiğini, kayıp nedenlerini ve aylara göre dağılımı gösterir.</p>
      <ul>
        <li>Dönemi üstteki düğmelerle (Bu yıl, Bu çeyrek…) ya da tarihlerle seçin.</li>
        <li><b>Projeler</b> tablosunu proje ya da müşteri adına, duruma ve proje yöneticisine göre süzebilirsiniz. <b>Projeleri CSV indir</b> süzdüğünüz projeleri Excel'de açılabilen bir dosya olarak indirir.</li>
        <li>Tutarlar müşteriye verilen teklif tutarlarıdır (kurum payı ve tolerans dahil). Bir projenin değeri son gönderilen teklifidir.</li>
        <li>Hiç gönderilmemiş projelerde taslak tutar "taslak" notuyla görünür; toplamlara girmez.</li>
        <li>Proje yöneticileri yalnızca kendi projelerini görür.</li>
      </ul>
      <h3>Ekip</h3>
      <p>Takım lideri ve yöneticiler için: her proje yöneticisinin açık tekliflerini ve yaklaşan yanıt tarihlerini tek yerde gösterir. Ortak yürütülen projeler iki kişide de görünür, toplamlarda bir kez sayılır.</p>
    </>
  },
  {
    id: 'yonetim', title: 'Kullanıcılar, gider kategorileri ve değişiklik kaydı', who: 'Yönetici',
    body: <>
      <h3>Kullanıcılar</h3>
      <p>CostCast'e yalnızca burada eklediğiniz kişiler girebilir; kişiler kurum hesaplarıyla giriş yapar. Kişiyi kurum kullanıcı adıyla ekleyin ve rollerini seçin. Ayrılan birini silmek yerine <b>pasif</b> yapın: giriş yapamaz ama geçmiş kayıtları korunur. Kendi yönetici yetkinizi kaldıramazsınız; en az bir aktif yönetici her zaman kalır.</p>
      <h3>Gider kategorileri</h3>
      <p>Diğer gider kalemlerinde seçilen kategoriler (Seyahat, Demirbaş…) ve grafiklerdeki sıraları. Ad değişikliği tüm Rev'lerde görünür. Kullanılan bir kategori silinemez; artık seçilmesin istiyorsanız pasif yapın.</p>
      <h3>Değişiklik kaydı</h3>
      <p>Takım lideri ve yöneticiler için: kim, ne zaman, ne yaptı. Kişiye, projeye, türe ve tarihe göre süzebilirsiniz. Kayıtlar değiştirilemez ve silinemez.</p>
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
      <dt>Fiyat tarihi</dt><dd>Diğer gider fiyatlarının alındığı ay; fiyat artışı bu aydan satın alma ayına kadar eklenir.</dd>
      <dt>Kurum payı</dt><dd>Maliyetin üzerine eklenen kurum payı oranı.</dd>
      <dt>Tolerans</dt><dd>Öngörülemeyen giderler için maliyetin üzerine eklenen oran.</dd>
      <dt>Bizim sözleşmemiz</dt><dd>Müşterinin sözleşmesinin, bizim değişikliklerimizle (Word'de izlenen değişiklikler) düzenlenmiş hâli. Müşterinin bir sonraki dosyası bununla karşılaştırılır.</dd>
      <dt>Dondurmak</dt><dd>Gönderilen Rev'in tutarlarını, varsayımlarını ve belgelerini değiştirilemez yapmak.</dd>
      <dt>Senaryo</dt><dd>Pazarlıkta denenen değişiklikler (süre, kişi sayısı, çalışma oranı, fiyat); Rev'i değiştirmez.</dd>
      <dt>Açık konu</dt><dd>Müşteriyle henüz netleşmemiş, takip edilen konu; projenin tüm Rev'lerinde görünür.</dd>
      <dt>Sıra bizde / Müşteride</dt><dd>Açık projenin durumu: son Rev taslaksa sıra bizde, gönderildiyse müşteride.</dd>
    </dl>
  },
  {
    id: 'sss', title: 'Sık sorulan sorular',
    body: <div className="stack" style={{ gap: 8 }}>
      <details><summary>Gönderdiğim Rev'de hata var, ne yapmalıyım?</summary><p>Daha yeni bir Rev açmadıysanız Rev özetinde <b>Kilidi aç</b>'a basın, nedenini yazın, düzeltip yeniden gönderildi olarak işaretleyin. Yeni Rev açtıysanız düzeltmeyi yeni Rev'de yapın.</p></details>
      <details><summary>Yeni Rev aç düğmesini bulamıyorum.</summary><p>Yeni Rev ancak son Rev gönderildi olarak işaretlendikten sonra açılabilir. Düğme proje sayfasının üstünde ve gönderilmiş son Rev'in özetinde görünür.</p></details>
      <details><summary>Unvan maliyetleri değişti; taslak Rev'im ne olacak?</summary><p>Taslak Rev'de bir uyarı çıkar. Yeni tutarlara geçmeyi ya da eski tutarlarla devam etmeyi seçersiniz; seçiminizi Rev'i gönderene kadar değiştirebilirsiniz. Gönderilmiş Rev'ler değişmez.</p></details>
      <details><summary>Unvan tutarları arttı ama teklifim düştü.</summary><p>Yeni tablo, geçerli olduğu ayda maaş güncellemesinin yerine geçer. Tablo bir artış ayından (örn. Temmuz) geçerliyse ve tutarlar o ayın artışını içermiyorsa teklif düşer. Taslak Rev'inizde eski tutarlarla devam etmeyi seçebilirsiniz; takım lideri de doğru tutarlarla daha ileri tarihli yeni bir tablo girebilir. Bkz. <a href="#unvanlar">Unvan maliyetlerini güncellemek</a>.</p></details>
      <details><summary>Teklif belgesi "Belgede eski tutar var" diyor.</summary><p>Belgeyi oluşturduktan sonra maliyet ya da varsayımlar değişti. Teklif belgesi sekmesinde belgeyi yeniden oluşturun.</p></details>
      <details><summary>"Henüz bilinmiyor" dediğim madde yüzünden gönderemiyorum.</summary><p>Bu yanıt geçicidir. Maddenin maliyeti ya da süreyi etkileyip etkilemediğine karar verip başka bir seçeneğe çevirin.</p></details>
      <details><summary>Proje yöneticisi olarak unvan tutarlarını değiştiremiyorum.</summary><p>Unvan maliyetlerini, birimleri ve varsayılan oranları takım liderleri ve yöneticiler değiştirir. Kendi Rev'inizin oranlarını (maaş artışları, fiyat artışı, kurum payı, tolerans, kur) ise o Rev'in Varsayımlar ve dönemler sekmesinden değiştirebilirsiniz.</p></details>
      <details><summary>TL karşılıkları neden Rev'den Rev'e farklı?</summary><p>Her Rev kendi kurunu saklar ve gönderilince kur da dondurulur. Yeni açılan her Rev günün varsayılan kuruyla başlar; taslak Rev'in kurunu Varsayımlar ve dönemler sekmesinden değiştirebilirsiniz.</p></details>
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
          <p className="muted">Ne yapmak istiyorsunuz? Soldaki listeden konuyu seçin ya da arayın.</p>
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
