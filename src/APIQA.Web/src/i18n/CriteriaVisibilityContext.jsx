import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react';
import { CHAR_LABELS, defaultVisibility, visibleChars } from '../lib/quality';
import { criteriaApi } from '../services/apiClient';

const STORAGE = 'apiqa.criteriaVisibility';
const CriteriaVisibilityContext = createContext(null);

function readCache() {
  try {
    return { ...defaultVisibility(), ...JSON.parse(localStorage.getItem(STORAGE) || '{}') };
  } catch {
    return defaultVisibility();
  }
}

function writeCache(map) {
  localStorage.setItem(STORAGE, JSON.stringify(map));
}

export function CriteriaVisibilityProvider({ children }) {
  const [visibility, setVisibility] = useState(readCache);
  const [items, setItems] = useState(CHAR_LABELS);

  useEffect(() => {
    const token = localStorage.getItem('token') || '';
    if (token.split('.').length !== 3) return undefined;
    let cancelled = false;
    criteriaApi.list()
      .then(({ data }) => {
        if (cancelled || !Array.isArray(data)) return;
        const next = defaultVisibility();
        const byKey = Object.fromEntries(data.map((row) => [row.key, row]));
        data.forEach((row) => {
          if (row?.key) next[row.key] = row.visible !== false;
        });
        writeCache(next);
        setVisibility(next);
        setItems(CHAR_LABELS.map((c) => ({
          ...c,
          weight: typeof byKey[c.key]?.weight === 'number' ? byKey[c.key].weight : c.weight
        })));
      })
      .catch(() => {
        if (!cancelled) setVisibility(readCache());
      });
    return () => { cancelled = true; };
  }, []);

  const setVisible = useCallback(async (key, visible) => {
    setVisibility((current) => {
      const next = { ...current, [key]: visible };
      writeCache(next);
      return next;
    });
    const token = localStorage.getItem('token') || '';
    if (token.split('.').length !== 3) return;
    try {
      await criteriaApi.setVisible(key, visible);
    } catch {
      /* local cache already updated; API may be unavailable */
    }
  }, []);

  const value = useMemo(() => ({
    visibility,
    items,
    visible: visibleChars(visibility).map((c) => items.find((x) => x.key === c.key) || c),
    isVisible: (key) => visibility[key] !== false,
    setVisible
  }), [visibility, items, setVisible]);

  return (
    <CriteriaVisibilityContext.Provider value={value}>
      {children}
    </CriteriaVisibilityContext.Provider>
  );
}

export function useCriteriaVisibility() {
  const ctx = useContext(CriteriaVisibilityContext);
  if (!ctx) throw new Error('useCriteriaVisibility must be used within CriteriaVisibilityProvider');
  return ctx;
}
