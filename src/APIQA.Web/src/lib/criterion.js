import { CHAR_LABELS, fmt, withProjectWeights } from './quality';

export const PASS = 85;
export const WARN = 70;
export const MIN_SEC = 85;
export const ABS_MIN_SEC = 50;
export const TTFB_SLA_MS = 500;

export function num(v) {
  if (v == null || v === '') return null;
  const n = Number(v);
  return Number.isFinite(n) ? n : null;
}

export function as01(v) {
  const n = num(v);
  if (n == null) return null;
  return n > 1 ? n / 100 : n;
}

export function asPct(v) {
  const n = as01(v);
  return n == null ? null : n * 100;
}

export function criterionTone(score, gateCfg) {
  const n = num(score);
  if (n == null) return 'na';
  const pass = num(gateCfg?.passThreshold) ?? PASS;
  const warn = num(gateCfg?.warnThreshold) ?? WARN;
  if (n >= pass) return 'pass';
  if (n >= warn) return 'warn';
  return 'fail';
}

export function contribution(weight, score) {
  const s = num(score);
  if (s == null) return null;
  return weight * s;
}

export function metricsOf(latest) {
  return latest?.metrics || {};
}

export function extrasOf(latest) {
  return latest?.extras || {};
}

export function warningsOf(latest) {
  return Array.isArray(latest?.warnings) ? latest.warnings : [];
}

export function scoreOf(latest, key) {
  return num(latest?.scores?.[key]);
}

export function charMeta(key, gate) {
  return withProjectWeights(gate).find((c) => c.key === key);
}

export function ok(pass) {
  if (pass == null) return null;
  return !!pass;
}

export function gateReason(latest, gateCfg, t = (k, v) => k) {
  const q = num(latest?.overallScore);
  const sec = num(latest?.scores?.security);
  const pass = gateCfg?.passThreshold ?? PASS;
  const warn = gateCfg?.warnThreshold ?? WARN;
  const minSec = Math.max(gateCfg?.minSecurityScore ?? MIN_SEC, ABS_MIN_SEC);
  if (q == null) return null;
  if (sec != null && sec < ABS_MIN_SEC) {
    return t('card.blockSecFloor', { sec: fmt(sec, 1), n: ABS_MIN_SEC });
  }
  if (sec != null && sec < warn) {
    return t('card.blockSecWarn', { sec: fmt(sec, 1), n: warn });
  }
  const decision = q >= pass ? 'PASS' : q >= warn ? 'WARN' : 'BLOCK';
  const qPart = q >= pass ? `Q = ${fmt(q, 1)} ≥ ${pass}` : q >= warn ? `Q = ${fmt(q, 1)} ≥ ${warn}` : `Q = ${fmt(q, 1)} < ${warn}`;
  const secPart = sec == null
    ? t('card.secNoData')
    : sec >= minSec ? `Sec = ${fmt(sec, 1)} ≥ ${minSec}` : `Sec = ${fmt(sec, 1)} < ${minSec}`;
  return `${decision}: ${qPart}; ${secPart}`;
}

export function deltas(latest, previous) {
  if (!latest?.scores || !previous?.scores) return [];
  return CHAR_LABELS.map((c) => {
    const now = num(latest.scores[c.key]);
    const was = num(previous.scores[c.key]);
    if (now == null || was == null) return null;
    return { key: c.key, was, now, delta: now - was };
  }).filter(Boolean);
}

export function historySeries(history, pick) {
  return (history || []).map((h) => ({
    t: h.measuredAt,
    ...pick(h)
  })).filter((row) => Object.keys(row).some((k) => k !== 't' && row[k] != null));
}

export function sourceOf(latest, key) {
  return extrasOf(latest).sources?.[key] || extrasOf(latest).sources?.[key === 'functional' ? 'func' : key];
}
