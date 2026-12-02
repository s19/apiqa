import { useEffect, useRef, useState } from 'react';
import { useLocale } from '../i18n/LocaleContext';

const OPTIONS = [
  { code: 'RU', text: 'Русский', flag: '/flags/ru.svg' },
  { code: 'KZ', text: 'Қазақша', flag: '/flags/kz.svg' },
  { code: 'EN', text: 'English', flag: '/flags/us.svg' }
];

export default function LanguageSwitcher() {
  const { lang, setLang, t } = useLocale();
  const [open, setOpen] = useState(false);
  const rootRef = useRef(null);

  useEffect(() => {
    if (!open) return undefined;
    const onPointer = (e) => {
      if (!rootRef.current?.contains(e.target)) setOpen(false);
    };
    const onKey = (e) => {
      if (e.key === 'Escape') setOpen(false);
    };
    document.addEventListener('mousedown', onPointer);
    document.addEventListener('keydown', onKey);
    return () => {
      document.removeEventListener('mousedown', onPointer);
      document.removeEventListener('keydown', onKey);
    };
  }, [open]);

  return (
    <div className="language-switcher" ref={rootRef}>
      <button
        type="button"
        className="language-switcher-btn"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-label={t('lang')}
        onClick={() => setOpen((v) => !v)}
      >
        {t('lang')}
      </button>
      {open && (
        <ul className="language-switcher-menu" role="listbox">
          {OPTIONS.map((item) => (
            <li key={item.code}>
              <button
                type="button"
                role="option"
                aria-selected={lang === item.code}
                className={lang === item.code ? 'active' : ''}
                onClick={() => {
                  setLang(item.code);
                  setOpen(false);
                }}
              >
                <img src={item.flag} alt="" width="32" height="22" />
                {item.text}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
