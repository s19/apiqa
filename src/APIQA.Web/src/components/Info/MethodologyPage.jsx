import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export default function MethodologyPage() {
  const { t } = useLocale();

  return (
    <div className="space-y-4 max-w-3xl">
      <PageHeader title={t('methodology.title')} subtitle={t('methodology.subtitle')} />
      <div className="card p-6 space-y-4 text-sm leading-relaxed text-slate-600">
        <p>{t('methodology.p1')}</p>
        <p>{t('methodology.p2')}</p>
        <p>{t('methodology.p3')}</p>
      </div>
    </div>
  );
}
