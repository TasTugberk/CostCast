import { useEffect, useState, type InputHTMLAttributes } from 'react';
import { parseTr } from './format';

/** An amount as a field shows it: thousands with dots, cents only when there are any (4.500 or 4.500,5). */
export const amountText = (n: number) => (n ? n.toLocaleString('tr-TR', Number.isInteger(n) ? { maximumFractionDigits: 0 } : { minimumFractionDigits: 2, maximumFractionDigits: 2 }) : '');

/**
 * A money field: what the person types stays as typed (the caret does not jump, cents can be entered) and is
 * formatted when they leave the field. onChange gets the number (0 when empty).
 */
export function AmountInput({ value, onChange, ...rest }: { value: number; onChange: (n: number) => void } & Omit<InputHTMLAttributes<HTMLInputElement>, 'value' | 'onChange'>) {
  const [text, setText] = useState(amountText(value));
  const [focused, setFocused] = useState(false);
  // A new value from outside (reset, another Rev) is shown unless the person is typing in this field.
  useEffect(() => { if (!focused) setText(amountText(value)); }, [value, focused]);
  return (
    <input {...rest} inputMode="decimal" value={text}
      onFocus={() => setFocused(true)}
      onChange={(e) => {
        setText(e.target.value);
        // Empty is 0; something unreadable (e.g. "1,5,7") keeps the last amount and is put back on leaving the field.
        const n = parseTr(e.target.value);
        if (!e.target.value.trim()) onChange(0); else if (Number.isFinite(n) && n >= 0) onChange(n);
      }}
      onBlur={() => { setFocused(false); setText(amountText(value)); }} />
  );
}
