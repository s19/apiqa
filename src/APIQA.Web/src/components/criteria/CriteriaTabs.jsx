import { useEffect, useState } from 'react';
import { useLocale } from '../../i18n/LocaleContext';
import { useCriteriaVisibility } from '../../i18n/CriteriaVisibilityContext';
import { CriterionDetail } from './CriterionPage';

export default function CriteriaTabs({ ctx }) {
  const { t } = useLocale();
  const { visible } = useCriteriaVisibility();
  const [key, setKey] = useState(visible[0]?.key || '');

  useEffect(() => {
    if (!visible.some((item) => item.key === key)) setKey(visible[0]?.key || '');
  }, [visible, key]);

  if (!visible.length || !key) return null;

  return (
    <section className="criteria-tabs">
      <div className="criteria-tablist" role="tablist" aria-label={t('nav.criteria')}>
        {visible.map((item) => (
          <button
            key={item.key}
            type="button"
            role="tab"
            aria-selected={item.key === key}
            className={item.key === key ? 'active' : ''}
            onClick={() => setKey(item.key)}
          >
            {t(`char.${item.key}`)}
          </button>
        ))}
      </div>
      <div role="tabpanel">
        <CriterionDetail criterionKey={key} ctx={ctx} embedded />
      </div>
    </section>
  );
}
