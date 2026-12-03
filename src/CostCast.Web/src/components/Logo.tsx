/** CostCast mark: rising cost bars with a forecast arrow. */
export function Logo({ size = 32 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <rect width="32" height="32" rx="8" fill="#1E3A8A" />
      <rect x="7" y="18" width="4.5" height="8" rx="1.2" fill="#60A5FA" />
      <rect x="13.75" y="14" width="4.5" height="12" rx="1.2" fill="#BFDBFE" />
      <rect x="20.5" y="10.5" width="4.5" height="15.5" rx="1.2" fill="#FFFFFF" />
      <path d="M6 14 L12.5 9.5 L17.5 11 L25.5 5.5" fill="none" stroke="#FACC15" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" />
      <path d="M21.5 5.2 L25.5 5.5 L25 9.4" fill="none" stroke="#FACC15" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}
