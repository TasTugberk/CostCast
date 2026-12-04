import { useEffect, useState } from 'react';
import { api } from './api';

let cached: Promise<boolean> | null = null;

/** Whether Azure DevOps is on for this installation (null while loading). Asked once per page load. */
export function useAzureEnabled(): boolean | null {
  const [enabled, setEnabled] = useState<boolean | null>(null);
  useEffect(() => {
    cached ??= api<{ enabled: boolean }>('/api/azure/status').then((s) => s.enabled).catch(() => false);
    let live = true;
    cached.then((v) => { if (live) setEnabled(v); });
    return () => { live = false; };
  }, []);
  return enabled;
}
