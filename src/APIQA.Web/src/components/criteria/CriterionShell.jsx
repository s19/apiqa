import { fmt } from '../../lib/quality';
import { charMeta, contribution, criterionTone, extrasOf, num, sourceOf, warningsOf } from '../../lib/criterion';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export function Missing({ label }) {
  const { t } = useLocale();
  return <span className="missing-data">{label || t('card.noData')}</span>;
}

export function Value({ value, digits = 1, suffix = '', fallback }) {
  if (value == null || Number.isNaN(Number(value))) return <Missing label={fallback} />;
  return <>{fmt(value, digits)}{suffix}</>;
}

export function Check({ ok, yes, no }) {
  const { t } = useLocale();
  if (ok == null) return <Missing />;
  return (
    <span className={ok ? 'check-yes' : 'check-no'}>
      {ok ? (yes || t('card.yes')) : (no || t('card.no'))}
    </span>
  );
}

export function Submetric({ name, weight, value, unit, goal, ok, children }) {
  const { t } = useLocale();
  const pct = weight == null ? null : Math.round(weight * 1000) / 10;
  const weightText = pct == null ? null : (Number.isInteger(pct) ? String(pct) : pct.toFixed(1));
  return (
    <tr>
      <td>
        <strong>{name}</strong>
        {weightText != null && <span className="sub-weight">{t('card.subWeight', { n: weightText })}</span>}
      </td>
      <td><Value value={value} suffix={unit} digits={value != null && Math.abs(value) < 10 ? 2 : 1} /></td>
      <td>{goal || <Missing />}</td>
      <td><Check ok={ok} /></td>
      {children}
    </tr>
  );
}

export default function CriterionShell({
  ctx, criterionKey, subtitle, children, checklist, diagnostics, source, embedded = false
}) {
  const { t } = useLocale();
  const meta = charMeta(criterionKey, ctx.gate);
  const score = num(ctx.latest?.scores?.[criterionKey]);
  const weight = meta?.weight ?? 0;
  const contrib = contribution(weight, score);
  const tone = criterionTone(score, ctx.gate);
  const warnings = warningsOf(ctx.latest);
  const src = source || sourceOf(ctx.latest, criterionKey);
  const extras = extrasOf(ctx.latest);

  return (
    <div className="space-y-4">
      {!embedded && (
        <PageHeader title={t(`char.${criterionKey}`)} subtitle={subtitle}>
          {ctx.reload && <button className="refresh" type="button" onClick={ctx.reload}>{t('header.refresh')}</button>}
        </PageHeader>
      )}
      {ctx.error && <p className="login-error">{ctx.error}</p>}
      <article className="criterion-card">
        <header className="criterion-head">
          <div>
            <p className="criterion-kicker">{t('card.score')}</p>
            <p className={`criterion-score tone-${tone}`}>{score == null ? '—' : fmt(score, 1)}</p>
            <div className={`score-track tone-${tone}`} aria-hidden>
              <i style={{ width: `${score == null ? 0 : Math.max(0, Math.min(100, score))}%` }} />
            </div>
          </div>
          <ul className="criterion-meta">
            <li><span>{t('card.weight')}</span><b>{(weight * 100).toFixed(0)}%</b></li>
            <li><span>{t('card.contribution')}</span><b>{contrib == null ? '—' : `${fmt(contrib, 1)} ${t('card.points')}`}</b></li>
            <li><span>{t('card.status')}</span><b className={`gate-pill ${tone}`}>{tone === 'pass' ? 'PASS' : tone === 'warn' ? 'WARN' : tone === 'fail' ? 'FAIL' : t('card.noData')}</b></li>
          </ul>
        </header>
        <p className="criterion-formula">
          {t(`char.${criterionKey}`)} {weight.toFixed(2).replace('.', ',')} × {score == null ? '—' : fmt(score, 0)} = {contrib == null ? '—' : fmt(contrib, 1)} {t('card.points')}
        </p>
        {src && <p className="criterion-source">{t('card.source')}: {src}</p>}
        {children}
        {checklist?.length > 0 && (
          <section className="criterion-block">
            <h3>{t('card.checklist')}</h3>
            <ul className="check-list">
              {checklist.map((item) => (
                <li key={item.label}>
                  <span>{item.label}</span>
                  <Check ok={item.ok} />
                </li>
              ))}
            </ul>
          </section>
        )}
        {diagnostics?.length > 0 && (
          <section className="criterion-block">
            <h3>{t('card.diagnostics')}</h3>
            <ul className="diag-list">
              {diagnostics.map((d) => <li key={d}>{d}</li>)}
            </ul>
          </section>
        )}
        {warnings.length > 0 && (
          <section className="criterion-block">
            <h3>{t('card.warnings')}</h3>
            <ul className="warn-list">
              {warnings.map((w) => <li key={w}>{w}</li>)}
            </ul>
          </section>
        )}
        {criterionKey === 'documentation' && extras.readmePresent != null && (
          <p className="info-note">{t('card.readmeInfo')}: <Check ok={!!extras.readmePresent} /></p>
        )}
      </article>
    </div>
  );
}
