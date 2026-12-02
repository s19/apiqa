import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { useParams } from 'react-router-dom';
import { useQualityContext } from '../../hooks/useQualityContext';
import { fmt, withProjectWeights } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import { useCriteriaVisibility } from '../../i18n/CriteriaVisibilityContext';
import PageHeader from '../shell/PageHeader';

export default function CriteriaPage() {
  const { t, locale } = useLocale();
  const { key } = useParams();
  const { latest, history, gate } = useQualityContext();
  const { visible } = useCriteriaVisibility();
  const scores = latest?.scores || {};
  const weighted = withProjectWeights(gate);
  const rows = key ? weighted.filter((c) => c.key === key) : weighted.filter((c) => visible.some((v) => v.key === c.key));
  const current = rows[0];
  const title = key ? t(`char.${key}`) : t('criteria.title');
  const value = current ? Number(scores[current.key] ?? 0) : 0;
  const series = history.map((h) => ({
    t: new Date(h.measuredAt).toLocaleDateString(locale),
    score: Number(h.scores?.[current?.key] ?? 0)
  }));

  return (
    <div className="space-y-4">
      <PageHeader title={title} subtitle={t('criteria.subtitle')} />
      {current && (
        <div className="grid md:grid-cols-3 gap-3">
          <div className="card p-4">
            <p className="text-xs text-slate-500">{t('criteria.score')}</p>
            <p className="mt-2 text-3xl font-semibold text-navy-900">{latest ? fmt(value, 1) : '—'}</p>
          </div>
          <div className="card p-4">
            <p className="text-xs text-slate-500">{t('criteria.weight')}</p>
            <p className="mt-2 text-3xl font-semibold text-navy-900">{(current.weight * 100).toFixed(0)}%</p>
          </div>
          <div className="card p-4">
            <p className="text-xs text-slate-500">{t('criteria.contribution')}</p>
            <p className="mt-2 text-3xl font-semibold text-navy-900">{latest ? fmt(value * current.weight, 2) : '—'}</p>
          </div>
        </div>
      )}
      <div className="card p-4 h-80">
        <h2 className="text-sm font-medium mb-2">{t('criteria.trend')}</h2>
        {current && series.length ? (
          <ResponsiveContainer>
            <AreaChart data={series}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="t" tick={{ fontSize: 11 }} />
              <YAxis domain={[0, 100]} />
              <Tooltip />
              <Area type="monotone" dataKey="score" name={title} stroke={current.color} fill={current.color} fillOpacity={0.2} />
            </AreaChart>
          </ResponsiveContainer>
        ) : <p className="text-sm text-slate-400 pt-16 text-center">{t('criteria.emptyChart')}</p>}
      </div>
    </div>
  );
}
