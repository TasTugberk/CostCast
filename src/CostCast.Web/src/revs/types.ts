export type RevKind = 'Contract' | 'PriceOnly' | 'Specification';
/** Effect of a changed article: cost, time (süre), both, none; Unknown is temporary. */
export type ChangeImpact = 'NotEvaluated' | 'Cost' | 'Time' | 'CostAndTime' | 'No' | 'Unknown';
export type DocumentKind = 'ClientContract' | 'OurContract' | 'OfferLetter' | 'BackingFile';

export interface Assumptions {
  projectStart: string; durationMonths: number; priceDate: string;
  /** Salary raise percent of each calendar month, Ocak first (12 values; 0 = no raise). */
  salaryRaises: number[];
  priceIncreasePercent: number; kurumPayiPercent: number; tolerancePercent: number;
  usdRate: number; usdRateDate: string; titleCostTableId: number; titleCostTableDate: string;
  /** 'USD', or 'TRY' for a table saved before the switch to USD (converted at this Rev's rate). */
  titleCostTableCurrency: 'USD' | 'TRY';
}
export interface PersonnelLine { id: number | null; unitId: number; titleId: number; people: number; startMonth: number; months: number; workRatioPercent: number; copiedFromLineId: number | null }
/** An other cost line: a category (Seyahat, Demirbaş …) and an optional description (name). */
export interface OtherLine { id: number | null; categoryId: number; name: string; hint: string | null; price: number; purchaseMonth: number; copiedFromLineId: number | null }
export interface Cost {
  personnel: number; other: number; cost: number; kurumPayi: number; tolerance: number; offer: number; people: number; personMonths: number;
  units: { unit: string; cost: number; personMonths: number; people: number }[];
  rows: { lineId: number; cost: number; personMonths: number; firstMonth: string | null; lastMonth: string | null; runsPastProjectEnd: boolean }[];
  others: { lineId: number; cost: number; purchaseMonth: string }[];
  months: { month: string; personnel: number; other: number }[];
  /** Other costs added up per category. */
  categories: { categoryId: number; cost: number }[];
}
export interface ContractChange { id: number; articleNo: string; title: string | null; kind: 'Changed' | 'Added' | 'Removed' | 'AddedManually'; before: string | null; after: string | null; clientComment: string | null; impact: ChangeImpact; costLink: string | null }
export interface Note { id: number; author: string; createdAt: string; text: string; publishState: 'NotRequested' | 'Pending' | 'Published' | 'Failed'; azureWorkItemId: number | null; azureUrl: string | null; publishError: string | null;
  /** When the text was last fixed (null: as written); canEdit: the viewer wrote it or is a team lead. */
  editedAt: string | null; canEdit: boolean }
export interface Issue { id: number; text: string; articleNo: string | null; revNumber: number | null; done: boolean }
export interface Doc { id: number; kind: DocumentKind; fileName: string; size: number; uploadedAt: string; uploadedBy: string; replaced: boolean; offerAmount: number | null; comparisonNote: string | null }
export interface Step { key: string; label: string; done: boolean; detail: string }
export interface OfferLetterSettings { template: string; validityDays: number; signer: string; intro: 'contract' | 'price' | 'spec'; showTable: boolean; showPersonMonths: boolean; showSharesSeparately: boolean; showPaymentPlan: boolean; showAmountInWords: boolean; showUsd: boolean; showVatNote: boolean }

export interface RevDetail {
  id: number; projectId: number; projectName: string; client: string; projectOpen: boolean; azureDevOpsProject: string | null;
  number: number; kind: RevKind; status: 'Draft' | 'Sent'; reason: string | null; receivedOn: string | null; responseDue: string | null;
  sentOn: string | null; sentBy: string | null; copiedFromNumber: number | null; isLatest: boolean; editable: boolean; version: number;
  assumptions: Assumptions;
  titleCostUpdate: { newTableId: number; newTableDate: string; decided: boolean | null; offerWithCurrent: number; offerWithNew: number } | null;
  cost: Cost; personnel: PersonnelLine[]; others: OtherLine[];
  previous: { number: number; offer: number; personnel: PersonnelLine[]; others: OtherLine[] } | null;
  contractChanges: ContractChange[]; notes: Note[]; issues: Issue[]; documents: Doc[];
  paymentPlan: { condition: string; percent: number }[]; offerLetter: OfferLetterSettings; checklist: Step[]; revNumbers: number[];
  /** Units chosen for the project (Maliyet hesabı shows a section for each). */
  projectUnitIds: number[];
}

export const fileSize = (b: number) => (b > 1024 * 1024 ? (b / 1024 / 1024).toLocaleString('tr-TR', { maximumFractionDigits: 1 }) + ' MB' : Math.max(1, Math.round(b / 1024)) + ' KB');

/** Çalışma oranı choices (%), the same in Maliyet hesabı and Pazarlık. */
export const WORK_RATIOS = [10, 20, 25, 30, 40, 50, 60, 70, 75, 80, 90, 100];
