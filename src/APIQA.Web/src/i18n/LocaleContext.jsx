import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { LANG_TAGS, LOCALE_TAGS, strings } from './strings';

const LocaleContext = createContext(null);

function lookup(dict, key) {
  return key.split('.').reduce((acc, part) => (acc == null ? acc : acc[part]), dict);
}

export function LocaleProvider({ children }) {
  const [lang, setLangState] = useState(() => {
    const saved = localStorage.getItem('apiqa.lang');
    return saved === 'KZ' || saved === 'EN' ? saved : 'RU';
  });

  const setLang = useCallback((next) => {
    setLangState(next);
    localStorage.setItem('apiqa.lang', next);
  }, []);

  useEffect(() => {
    document.documentElement.lang = LANG_TAGS[lang] || 'ru';
  }, [lang]);

  const t = useCallback((key, vars) => {
    const dict = strings[lang] || strings.RU;
    let value = lookup(dict, key) ?? lookup(strings.RU, key) ?? key;
    if (vars) {
      Object.entries(vars).forEach(([k, v]) => {
        value = String(value).replaceAll(`{${k}}`, String(v ?? ''));
      });
    }
    return value;
  }, [lang]);

  const value = useMemo(
    () => ({ lang, setLang, t, locale: LOCALE_TAGS[lang] || 'ru-RU' }),
    [lang, setLang, t]
  );

  return <LocaleContext.Provider value={value}>{children}</LocaleContext.Provider>;
}

export function useLocale() {
  const ctx = useContext(LocaleContext);
  if (!ctx) throw new Error('useLocale must be used within LocaleProvider');
  return ctx;
}
