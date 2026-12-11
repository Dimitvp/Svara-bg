/**
 * Suggests a correction for a mistyped email domain ("gmaill.com", "3gmail.con"), so a player
 * notices the typo before registering and the confirmation email does not go nowhere.
 */

// Popular domains with Bulgarian players, plus a few look-alikes so a real "email.com"
// or "gmx.de" is never "corrected" into something else.
const KNOWN_DOMAINS = [
  'gmail.com', 'googlemail.com', 'abv.bg', 'mail.bg', 'dir.bg', 'yahoo.com', 'ymail.com',
  'hotmail.com', 'outlook.com', 'live.com', 'msn.com', 'icloud.com', 'me.com', 'mac.com',
  'proton.me', 'protonmail.com', 'pm.me', 'aol.com', 'mail.com', 'email.com',
  'gmx.com', 'gmx.de', 'gmx.net', 'yandex.com', 'mail.ru',
];

const TLD_TYPOS: Record<string, string> = {
  con: 'com', cmo: 'com', comm: 'com', cm: 'com', om: 'com', vom: 'com', xom: 'com',
  bgg: 'bg', gb: 'bg',
};

export function suggestEmailCorrection(email: string): string | null {
  const at = email.lastIndexOf('@');
  if (at <= 0) return null;

  const local  = email.slice(0, at);
  const domain = email.slice(at + 1).trim().toLowerCase();
  if (!domain.includes('.') || KNOWN_DOMAINS.includes(domain)) return null;

  const tldFixed = fixTld(domain);
  const closest  = closestKnownDomain(tldFixed);
  const suggestion = closest ?? (tldFixed !== domain ? tldFixed : null);

  return suggestion ? `${local}@${suggestion}` : null;
}

function fixTld(domain: string): string {
  const dot = domain.lastIndexOf('.');
  const fix = TLD_TYPOS[domain.slice(dot + 1)];
  return fix ? `${domain.slice(0, dot + 1)}${fix}` : domain;
}

function closestKnownDomain(domain: string): string | null {
  if (KNOWN_DOMAINS.includes(domain)) return domain;

  // Short domains like abv.bg only tolerate one slip, or every short domain would match one.
  const maxDistance = domain.length <= 6 ? 1 : 2;
  let best: string | null = null;
  let bestDistance = maxDistance + 1;

  for (const known of KNOWN_DOMAINS) {
    const distance = editDistance(domain, known);
    if (distance < bestDistance) {
      best = known;
      bestDistance = distance;
    }
  }
  return best;
}

/** Optimal string alignment distance: Levenshtein plus swapped neighbours ("hotmial"). */
function editDistance(a: string, b: string): number {
  const d: number[][] = Array.from({ length: a.length + 1 }, (_, i) =>
    Array.from({ length: b.length + 1 }, (_, j) => (i === 0 ? j : j === 0 ? i : 0)));

  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      const cost = a[i - 1] === b[j - 1] ? 0 : 1;
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + cost);
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1])
        d[i][j] = Math.min(d[i][j], d[i - 2][j - 2] + 1);
    }
  }
  return d[a.length][b.length];
}
