/** "Kaydedilmemiş değişiklikleriniz kaldı" with Geri yükle / Yok say (see useDraft). */
export function DraftBanner({ at, onRestore, onDrop }: { at: number | null; onRestore: () => void; onDrop: () => void }) {
  if (at === null) return null;
  const d = new Date(at), today = new Date().toDateString() === d.toDateString();
  const time = d.toLocaleTimeString('tr-TR', { hour: '2-digit', minute: '2-digit' });
  const when = today ? 'bugün ' + time : d.toLocaleDateString('tr-TR', { day: 'numeric', month: 'long' }) + ' ' + time;
  return (
    <div role="status" className="banner gold">
      <span className="grow"><b>Kaydedilmemiş değişiklikleriniz kaldı</b> ({when}). Sayfa yenilendi ya da kapandı; değişiklikler bu tarayıcıda saklandı. Geri yüklemek ister misiniz?</span>
      <span className="row" style={{ gap: 8 }}>
        <button type="button" className="btn-sec" onClick={onDrop}>Yok say</button>
        <button type="button" className="btn-pri small-btn" onClick={onRestore}>Geri yükle</button>
      </span>
    </div>
  );
}
