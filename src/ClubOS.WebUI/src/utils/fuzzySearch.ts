export type FuzzyMatchType = 'exact' | 'prefix' | 'contains' | 'fuzzy';

export interface FuzzyMatchResult {
  score: number;
  type: FuzzyMatchType;
}

/** یکسان‌سازی کامل حروف فارسی/عربی، ارقام و حذف اعراب و نیم‌فاصله */
export function normalizePersian(raw: string): string {
  return (raw || '')
    .toLowerCase()
    .replace(/[\u064B-\u065F\u0670\u0640]/g, '') // اعراب و کشیده
    .replace(/[يیىئ]/g, 'ی')
    .replace(/[كک]/g, 'ک')
    .replace(/[آأإا]/g, 'ا')
    .replace(/ؤ/g, 'و')
    .replace(/[ةۀ]/g, 'ه')
    .replace(/[۰-۹]/g, (d) => String('۰۱۲۳۴۵۶۷۸۹'.indexOf(d)))
    .replace(/[٠-٩]/g, (d) => String('٠١٢٣٤٥٦٧٨٩'.indexOf(d)))
    .replace(/[\u200c\u200b]/g, ' ') // نیم‌فاصله به فاصله
    .replace(/\s+/g, ' ')
    .trim();
}

function compact(s: string): string {
  return normalizePersian(s).replace(/\s+/g, '');
}

/** فاصله Damerau-Levenshtein (با پشتیبانی از جابه‌جایی حروف مجاور مثل عیل ⇄ علی) */
function damerauLevenshtein(a: string, b: string): number {
  const m = a.length;
  const n = b.length;
  if (m === 0) return n;
  if (n === 0) return m;

  const dp: number[][] = Array.from({ length: m + 1 }, () => new Array(n + 1).fill(0));
  for (let i = 0; i <= m; i += 1) dp[i][0] = i;
  for (let j = 0; j <= n; j += 1) dp[0][j] = j;

  for (let i = 1; i <= m; i += 1) {
    for (let j = 1; j <= n; j += 1) {
      const cost = a[i - 1] === b[j - 1] ? 0 : 1;
      dp[i][j] = Math.min(
        dp[i - 1][j] + 1,
        dp[i][j - 1] + 1,
        dp[i - 1][j - 1] + cost
      );
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) {
        dp[i][j] = Math.min(dp[i][j], dp[i - 2][j - 2] + 1);
      }
    }
  }
  return dp[m][n];
}

function bigramDice(a: string, b: string): number {
  if (a.length < 2 || b.length < 2) return 0;
  const mapA = new Map<string, number>();
  for (let i = 0; i < a.length - 1; i += 1) {
    const bg = a.slice(i, i + 2);
    mapA.set(bg, (mapA.get(bg) || 0) + 1);
  }
  let inter = 0;
  for (let i = 0; i < b.length - 1; i += 1) {
    const bg = b.slice(i, i + 2);
    const c = mapA.get(bg) || 0;
    if (c > 0) {
      inter += 1;
      mapA.set(bg, c - 1);
    }
  }
  return (2 * inter) / (a.length - 1 + (b.length - 1));
}

function fuzzyTokenScore(qTok: string, tTok: string): number {
  if (!qTok || !tTok) return 0;
  if (qTok === tTok) return 100;
  if (tTok.startsWith(qTok)) return 90;
  if (tTok.includes(qTok) && qTok.length >= 2) return 82;

  const dist = damerauLevenshtein(qTok, tTok);
  const maxLen = Math.max(qTok.length, tTok.length);
  const ratio = 1 - dist / maxLen;

  const maxAllowedDist = maxLen <= 3 ? 1 : maxLen <= 6 ? 2 : 3;
  if (dist <= maxAllowedDist && ratio >= 0.45) {
    return Math.round(50 + ratio * 38);
  }

  const dice = bigramDice(qTok, tTok);
  if (dice >= 0.45) {
    return Math.round(dice * 75);
  }
  return 0;
}

/** امتیاز تطبیق تقریبی یک عبارت با یک متن هدف (۰ تا ۱۰۰) */
export function fuzzyScoreText(query: string, target: string): FuzzyMatchResult | null {
  const qNorm = normalizePersian(query);
  const tNorm = normalizePersian(target);
  if (!qNorm || !tNorm) return null;

  const qCompact = compact(qNorm);
  const tCompact = compact(tNorm);

  if (qNorm === tNorm || qCompact === tCompact) {
    return { score: 100, type: 'exact' };
  }
  if (tNorm.startsWith(qNorm) || tCompact.startsWith(qCompact)) {
    return { score: 94, type: 'prefix' };
  }
  if (tNorm.includes(qNorm) || tCompact.includes(qCompact)) {
    return { score: 88, type: 'contains' };
  }

  const qTokens = qNorm.split(' ').filter(Boolean);
  const tTokens = tNorm.split(' ').filter(Boolean);

  // تطبیق چندکلمه‌ای (حتی با جابه‌جایی نام و نام‌خانوادگی)
  let total = 0;
  let matchedCount = 0;
  for (const qt of qTokens) {
    let best = 0;
    for (const tt of tTokens) {
      const s = fuzzyTokenScore(qt, tt);
      if (s > best) best = s;
    }
    if (best >= 45) {
      matchedCount += 1;
      total += best;
    }
  }

  if (matchedCount === qTokens.length && qTokens.length > 0) {
    const avg = Math.round(total / qTokens.length);
    return { score: Math.min(86, avg), type: 'fuzzy' };
  }
  if (matchedCount > 0 && qTokens.length > 1) {
    const partial = Math.round((total / qTokens.length) * 0.8);
    if (partial >= 42) {
      return { score: partial, type: 'fuzzy' };
    }
  }

  // مقایسه فشرده کل رشته برای غلط تایپی در نام‌های مرکب (مثل امیر هسین ⇄ امیرحسین)
  if (qCompact.length >= 3) {
    const dist = damerauLevenshtein(qCompact, tCompact);
    const maxLen = Math.max(qCompact.length, tCompact.length);
    if (dist <= 3 && 1 - dist / maxLen >= 0.45) {
      return { score: Math.round(45 + (1 - dist / maxLen) * 35), type: 'fuzzy' };
    }
    const dice = bigramDice(qCompact, tCompact);
    if (dice >= 0.42) {
      return { score: Math.round(dice * 72), type: 'fuzzy' };
    }
  }

  return null;
}

export interface SearchableMemberFields {
  id: number;
  fullName: string;
  phone: string;
  memberCode?: string;
  cardNumber?: string;
  fingerprintIds?: number[];
}

export function fuzzyMatchMember(query: string, m: SearchableMemberFields): FuzzyMatchResult | null {
  const q = query.trim();
  if (!q) return null;

  const qDigits = normalizePersian(q).replace(/\D+/g, '');
  if (q.startsWith('#') && qDigits) {
    if ((m.fingerprintIds || []).some((fid) => String(fid) === qDigits)) {
      return { score: 96, type: 'prefix' };
    }
  }
  if (String(m.id) === qDigits && qDigits.length > 0) {
    return { score: 98, type: 'exact' };
  }
  if (m.memberCode && normalizePersian(m.memberCode) === normalizePersian(q)) {
    return { score: 98, type: 'exact' };
  }
  if (m.cardNumber && normalizePersian(m.cardNumber).includes(normalizePersian(q))) {
    return { score: 92, type: 'contains' };
  }
  if (qDigits.length >= 3 && m.phone) {
    const pDigits = normalizePersian(m.phone).replace(/\D+/g, '');
    if (pDigits.includes(qDigits)) {
      return { score: 90, type: 'contains' };
    }
    if (qDigits.length >= 7 && pDigits.length >= 7 && damerauLevenshtein(qDigits, pDigits) <= 1) {
      return { score: 72, type: 'fuzzy' };
    }
  }

  return fuzzyScoreText(q, m.fullName);
}
