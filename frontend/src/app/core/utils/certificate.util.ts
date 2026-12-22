import { toLocalDateIso } from './date.util';

/** Days before its last one when a certificate is worth renewing. */
const EXPIRING_DAYS = 60;

export type CertificateState = 'missing' | 'expired' | 'expiring' | 'valid';

/**
 * Whether a certificate counts today. It still does on its last day (`expiresOn`, a calendar day as the
 * API writes it); without one it does not expire.
 */
export function certificateState(
  number: string | null | undefined,
  expiresOn: string | null | undefined,
  today = new Date(),
): CertificateState {
  if (!number) return 'missing';
  const last = expiresOn?.slice(0, 10);
  if (!last) return 'valid';
  if (last < toLocalDateIso(today)) return 'expired';
  const soon = new Date(today.getFullYear(), today.getMonth(), today.getDate() + EXPIRING_DAYS);
  return last <= toLocalDateIso(soon) ? 'expiring' : 'valid';
}
