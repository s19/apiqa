import { Area, AreaChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { useQualityContext } from '../../hooks/useQualityContext';
import { fmt } from '../../lib/quality';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export default function ReliabilityPage() {
  const { t, locale } = useLocale();
  const ctx = useQualityContext();
  const details = ctx.latest?.details || {};
  const avail = details.availability;
  const availPct = avail == null ? null : avail <= 1 ? avail * 100 : avail;
  const series = ctx.history.map((h) => ({
    t: new Date(h.measuredAt).toLocaleDateString(locale),
    availability: h.details?.availability <= 1 ? (h.details?.availability ?? 0) * 100 : (h.details?.availability ?? 0),
    reliability: h.scores?.reliability ?? 0
  }));

  return (
    <div className="space-y-4">
      <PageHeader title={t('reliability.title')} subtitle={t('reliability.subtitle')} />
      <div className="grid md:grid-cols-3 gap-3">
        <div className="card p-4">
          <p className="text-xs text-slate-500">Availability</p>
          <p className="mt-2 text-3xl font-semibold text-navy-900">{fmt(availPct, 2)}%</p>
          <p className="text-xs text-slate-400 mt-1">{t('reliability.threshold')}</p>
        </div>
        <div className="card p-4">
          <p className="text-xs text-slate-500">Reliability score</p>
          <p className="mt-2 text-3xl font-semibold text-navy-900">{fmt(ctx.latest?.scores?.reliability, 1)}</p>
        </div>
        <div className="card p-4">
          <p className="text-xs text-slate-500">Error rate</p>
          <p className="mt-2 text-3xl font-semibold text-navy-900">
            {fmt(details.errorRate != null ? details.errorRate * (details.errorRate <= 1 ? 100 : 1) : null, 2)}%
          </p>
        </div>
      </div>
      <div className="card p-4 h-80">
        <h2 className="text-sm font-medium mb-2">{t('reliability.chart')}</h2>
        {series.length ? (
          <ResponsiveContainer>
            <AreaChart data={series}>
              <CartesianGrid strokeDasharray="3 3" stroke="#E2E8F0" />
              <XAxis dataKey="t" tick={{ fontSize: 11 }} />
              <YAxis domain={[0, 100]} />
              <Tooltip />
              <Area type="monotone" dataKey="availability" name="Availability %" stroke="#2563EB" fill="#BFDBFE" />
              <Area type="monotone" dataKey="reliability" name="Reliability" stroke="#10B981" fill="#A7F3D0" />
            </AreaChart>
          </ResponsiveContainer>
        ) : <p className="text-sm text-slate-400 pt-16 text-center">{t('reliability.empty')}</p>}
      </div>
    </div>
  );
}
