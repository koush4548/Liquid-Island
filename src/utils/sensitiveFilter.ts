// Mirrors LiquidIsland/Helpers/SensitiveDataFilter.cs for local clipboard privacy protection

const JWT_RE = /^eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}$/;
const API_KEY_RE =
  /\b(AKIA[0-9A-Z]{16}|sk-[A-Za-z0-9_-]{20,}|ghp_[A-Za-z0-9]{30,}|AIza[0-9A-Za-z_-]{35}|xox[baprs]-[A-Za-z0-9-]{10,}|pk_live_[A-Za-z0-9]{16,}|sk_live_[A-Za-z0-9]{16,})\b/;
const CARD_RE = /^(?:\d[ -]?){13,19}$/;

function passesLuhn(digits: string): boolean {
  let sum = 0;
  let dbl = false;
  for (let i = digits.length - 1; i >= 0; i--) {
    let d = digits.charCodeAt(i) - 48;
    if (dbl) {
      d *= 2;
      if (d > 9) d -= 9;
    }
    sum += d;
    dbl = !dbl;
  }
  return sum % 10 === 0;
}

function shannonEntropy(input: string): number {
  const freq = new Map<string, number>();
  for (const ch of input) freq.set(ch, (freq.get(ch) ?? 0) + 1);
  let entropy = 0;
  for (const count of freq.values()) {
    const p = count / input.length;
    entropy -= p * Math.log2(p);
  }
  return entropy;
}

export function detectSensitiveReason(text: string): string | null {
  const trimmed = text.trim();
  if (!trimmed) return 'Empty text';

  if (/-----BEGIN[\s\S]*PRIVATE KEY/i.test(trimmed)) return 'Private key material';
  if (JWT_RE.test(trimmed)) return 'JWT authentication token';
  if (API_KEY_RE.test(trimmed)) return 'API secret key';

  if (CARD_RE.test(trimmed)) {
    const digits = trimmed.replace(/\D/g, '');
    if (digits.length >= 13 && digits.length <= 19 && passesLuhn(digits)) {
      return 'Payment card number';
    }
  }

  if (!/\s/.test(trimmed) && trimmed.length >= 12 && trimmed.length <= 64) {
    const classes =
      (/[A-Z]/.test(trimmed) ? 1 : 0) +
      (/[a-z]/.test(trimmed) ? 1 : 0) +
      (/[0-9]/.test(trimmed) ? 1 : 0) +
      (/[^A-Za-z0-9]/.test(trimmed) ? 1 : 0);
    if (classes >= 3 && !/^https?:/i.test(trimmed) && !trimmed.includes('\\') && shannonEntropy(trimmed) >= 3.6) {
      return 'High-entropy password or secret';
    }
  }

  return null;
}
