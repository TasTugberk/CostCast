import type { Series } from './PeriodChart';
import type { Cost, OtherLine } from './types';

/** Diğer gider kategorisi (Seyahat, Demirbaş …) as /api/catalog sends it; lines = other cost lines that use it. */
export interface Category { id: number; name: string; active: boolean; lines: number }

/** Personnel is navy in every chart; categories take these in their admin order. */
export const PERSONNEL_COLOR = '#1E3A8A';
const COLORS = ['#60A5FA', '#F59E0B', '#10B981', '#A855F7', '#EF4444', '#14B8A6', '#EC4899', '#84CC16', '#94A3B8', '#0EA5E9'];

/** The same category always has the same color: its place in the admin's order. */
export function categoryColor(categories: Category[], id: number) {
  const i = categories.findIndex((c) => c.id === id);
  return COLORS[(i < 0 ? categories.length : i) % COLORS.length];
}

export const categoryName = (categories: Category[], id: number) => categories.find((c) => c.id === id)?.name ?? 'Diğer';

/** "Seyahat · Ankara saha ziyaretleri", or just the category (same as the server's label). */
export const otherLabel = (categories: Category[], o: Pick<OtherLine, 'categoryId' | 'name'>) =>
  o.name.trim() ? `${categoryName(categories, o.categoryId)} · ${o.name.trim()}` : categoryName(categories, o.categoryId);

/**
 * Chart series for a Rev: Personel, then each category that has an amount (in the admin's order), and the values of
 * every project month in that order. Other costs are placed in their purchase month.
 */
export function costSeries(categories: Category[], cost: Cost, others: OtherLine[]) {
  const used = categories.filter((c) => cost.categories.some((x) => x.categoryId === c.id && x.cost));
  // A category unknown to this page (e.g. just added) still shows, after the known ones.
  for (const x of cost.categories) if (x.cost && !used.some((c) => c.id === x.categoryId)) used.push({ id: x.categoryId, name: 'Diğer', active: true, lines: 0 });
  const series: Series[] = [{ label: 'Personel', color: PERSONNEL_COLOR }, ...used.map((c) => ({ label: c.name, color: categoryColor(categories, c.id) }))];
  const months = cost.months.map((m) => {
    const values = [m.personnel, ...used.map(() => 0)];
    cost.others.forEach((r, i) => {
      const line = others[i];
      if (!line || r.purchaseMonth.slice(0, 7) !== m.month.slice(0, 7)) return;
      const k = used.findIndex((c) => c.id === line.categoryId);
      if (k >= 0) values[k + 1] += r.cost;
    });
    return { month: m.month, values };
  });
  return { series, months, used };
}
