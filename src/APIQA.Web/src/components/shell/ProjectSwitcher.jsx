import { useEffect, useRef, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQualityContext } from '../../hooks/useQualityContext';
import { useLocale } from '../../i18n/LocaleContext';
import { buildHomeDemo } from '../../demo/homeFixtures';

export default function ProjectSwitcher() {
  const { t } = useLocale();
  const { projects, projectId, selectProject } = useQualityContext();
  const [params] = useSearchParams();
  const demo = params.get('demo') ? buildHomeDemo(params.get('demo')) : null;
  const list = demo?.quality.projects?.length ? demo.quality.projects : projects;
  const currentId = demo?.quality.projectId || projectId;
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

  return (
    <div className="language-switcher" ref={rootRef}>
      <button
        type="button"
        className="language-switcher-btn"
        aria-haspopup="listbox"
        aria-expanded={open}
        aria-label={t('header.project')}
        disabled={!list.length || !!demo}
        onClick={() => setOpen((value) => !value)}
      >
        {t('header.project')}
      </button>
      {open && list.length > 0 && (
        <ul className="language-switcher-menu" role="listbox" aria-label={t('header.project')}>
          {list.map((project) => (
            <li key={project.id}>
              <button
                type="button"
                role="option"
                aria-selected={project.id === currentId}
                className={project.id === currentId ? 'active' : ''}
                onClick={() => {
                  selectProject(project.id);
                  setOpen(false);
                }}
              >
                {project.name}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
