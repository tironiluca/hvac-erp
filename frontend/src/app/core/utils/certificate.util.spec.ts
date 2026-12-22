import { certificateState } from './certificate.util';

describe('certificateState', () => {
  const today = new Date(2026, 11, 22, 23, 30);
  const state = (expiresOn: string | null, number: string | null = 'C-1') =>
    certificateState(number, expiresOn, today);

  it('counts a certificate until the end of its last day', () => {
    expect(state('2026-12-22T00:00:00Z')).toBe('expiring');
    expect(state('2026-12-21T00:00:00Z')).toBe('expired');
  });

  it('says when it is about to expire', () => {
    expect(state('2027-02-20T00:00:00Z')).toBe('expiring');
    expect(state('2027-02-21T00:00:00Z')).toBe('valid');
  });

  it('takes one without an expiry as valid, and none as missing', () => {
    expect(state(null)).toBe('valid');
    expect(state(null, '')).toBe('missing');
    expect(state('2030-01-01T00:00:00Z', null)).toBe('missing');
  });
});
