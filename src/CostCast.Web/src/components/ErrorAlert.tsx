import { useEffect, useRef } from 'react';

/**
 * A server's error message at the top of a page. It scrolls into view when it appears or changes: the button that
 * caused it may be far down the page (a long form), and an error out of sight looks like nothing happened.
 */
export function ErrorAlert({ message }: { message: string }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { if (message) ref.current?.scrollIntoView({ block: 'nearest' }); }, [message]);
  if (!message) return null;
  return <div ref={ref} role="alert" className="alert-error" style={{ scrollMarginTop: 16 }}>{message}</div>;
}
