export const CHAR_LABELS = [
  { key: 'performance', label: 'Производительность', color: '#2F6BFF', weight: 0.12 },
  { key: 'reliability', label: 'Надёжность', color: '#3B82F6', weight: 0.24 },
  { key: 'scalability', label: 'Масштабируемость', color: '#7C3AED', weight: 0.09 },
  { key: 'functional', label: 'Функциональность', color: '#22C55E', weight: 0.17 },
  { key: 'security', label: 'Безопасность', color: '#F59E0B', weight: 0.25 },
  { key: 'compatibility', label: 'Совместимость', color: '#10B981', weight: 0.05 },
  { key: 'documentation', label: 'Документация', color: '#EAB308', weight: 0.04 },
  { key: 'portability', label: 'Переносимость', color: '#14B8A6', weight: 0.04 }
];

export function defaultVisibility() {
  return Object.fromEntries(CHAR_LABELS.map((c) => [c.key, true]));
}

export function visibleChars(visibility) {
  return CHAR_LABELS.filter((c) => visibility?.[c.key] !== false);
}

export function withProjectWeights(gate) {
  const w = gate?.weights;
  return CHAR_LABELS.map((c) => ({
    ...c,
    weight: typeof w?.[c.key] === 'number' ? w[c.key] : c.weight
  }));
}

export function gateTone(gate) {
  const g = String(gate || '').toLowerCase();
  if (g === 'pass' || g === 'success') return { bg: 'bg-emerald-50', text: 'text-emerald-700', border: 'border-emerald-200', label: 'PASS', tone: 'pass' };
  if (g === 'warn' || g === 'warning' || g === 'warm') return { bg: 'bg-amber-50', text: 'text-amber-700', border: 'border-amber-200', label: 'WARN', tone: 'warn' };
  if (g === 'incompleted' || g === 'incomplete') return { bg: 'bg-slate-50', text: 'text-slate-600', border: 'border-slate-300', label: 'incompleted', tone: 'na' };
  if (g === 'fail' || g === 'failed' || g === 'block') return { bg: 'bg-red-50', text: 'text-red-700', border: 'border-red-200', label: 'BLOCK', tone: 'fail' };
  return { bg: 'bg-slate-50', text: 'text-slate-500', border: 'border-slate-200', label: gate || 'N/A', tone: 'na' };
}

export function verdictText(value) {
  const raw = String(value ?? '').trim().toLowerCase();
  if (raw === 'pass' || raw === 'success') return 'PASS';
  if (raw === 'warn' || raw === 'warning' || raw === 'warm') return 'WARN';
  if (raw === 'fail' || raw === 'failed' || raw === 'block') return 'BLOCK';
  return String(value ?? '').trim();
}

export function fmt(n, digits = 1) {
  if (n == null || Number.isNaN(Number(n))) return '—';
  return Number(n).toFixed(digits);
}

export function asPercent(n) {
  if (n == null || Number.isNaN(Number(n))) return null;
  const v = Number(n);
  return v <= 1 ? v * 100 : v;
}

export function formatDateTime(value) {
  const date = value ? new Date(value) : null;
  if (!date || Number.isNaN(date.getTime())) return '—';
  const pad = (n) => String(n).padStart(2, '0');
  return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()}, ${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

export function clock(date, locale = 'ru-RU') {
  if (!date) return '—';
  return new Date(date).toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit', second: '2-digit' });
}

export function exportCsv(filename, rows) {
  const csv = rows.map((r) => r.map((c) => `"${String(c ?? '').replaceAll('"', '""')}"`).join(';')).join('\n');
  const blob = new Blob(['\uFEFF' + csv], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  a.click();
  URL.revokeObjectURL(url);
}
