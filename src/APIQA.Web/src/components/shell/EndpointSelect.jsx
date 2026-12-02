import { useEffect, useRef, useState } from 'react';
import { useQualityContext } from '../../hooks/useQualityContext';
import { useLocale } from '../../i18n/LocaleContext';

export default function EndpointSelect() {
  const { t } = useLocale();
  const { endpoints, endpointId, selectEndpoint } = useQualityContext();
  const [open, setOpen] = useState(false);
  const rootRef = useRef(null);

  useEffect(() => {
    if (!open) return undefined;
    const onPointer = (event) => {
      if (!rootRef.current?.contains(event.target)) setOpen(false);
    };
    const onKey = (event) => {
      if (event.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  if (!endpoints.length) return null;

  return (
    <div className="language-switcher" ref={rootRef}>
      <button
        type="button"
        className="language-switcher-btn"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-label={t('header.endpoint')}
        onClick={() => setOpen((value) => !value)}
      >
        {t('header.endpoint')}
      </button>
      {open && (
        <ul className="language-switcher-menu" role="listbox" aria-label={t('header.endpoint')}>
          {endpoints.map((endpoint) => (
            <li key={endpoint.id}>
              <button
                type="button"
                role="option"
                aria-selected={endpoint.id === endpointId}
                className={endpoint.id === endpointId ? 'active' : ''}
                onClick={() => {
                  selectEndpoint(endpoint.id);
                  setOpen(false);
                }}
              >
                {endpoint.method} {endpoint.name}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
