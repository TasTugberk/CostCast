import { describe, expect, it } from 'vitest';
import { tokenState, type AzureTokenStatus } from './AccountPage';

const base: AzureTokenStatus = { enabled: true, perUser: true, hasToken: true, setAt: '2026-12-01T09:00:00Z', expiresOn: null, error: null, tokensPageUrl: '', verified: true };
const inDays = (d: number) => new Date(Date.now() + d * 86_400_000).toISOString().slice(0, 10);

describe('tokenState', () => {
  it('reads the token status for the badge and reminders', () => {
    expect(tokenState({ ...base, hasToken: false }).kind).toBe('none');
    expect(tokenState(base).kind).toBe('ok');
    expect(tokenState({ ...base, expiresOn: inDays(60) }).kind).toBe('ok');
    expect(tokenState({ ...base, expiresOn: inDays(10) })).toMatchObject({ kind: 'soon' });
    expect(tokenState({ ...base, expiresOn: inDays(-2) })).toMatchObject({ kind: 'soon', label: 'Süresi doldu' });
    expect(tokenState({ ...base, error: 'geçersiz' }).kind).toBe('bad');
  });
});
