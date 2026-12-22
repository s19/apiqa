import { useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation, useNavigate } from 'react-router-dom';
import { NotificationContainer } from 'react-notifications';
import 'react-notifications/lib/notifications.css';
import { useDispatch } from 'react-redux';
import { ChevronDownIcon, ChevronLeftIcon, ChevronRightIcon, ClipboardDocumentListIcon } from '@heroicons/react/24/outline';
import { logout } from '../store/authSlice';
import { useLocale } from '../i18n/LocaleContext';

const A = '/assets';

export default function Layout() {
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const location = useLocation();
  const { t } = useLocale();
  const [collapsed, setCollapsed] = useState(false);
  const catalogsActive = location.pathname.startsWith('/projects') || location.pathname.startsWith('/catalogs');
  const [catalogsOpen, setCatalogsOpen] = useState(catalogsActive);

  useEffect(() => {
    if (catalogsActive) setCatalogsOpen(true);
  }, [catalogsActive]);

  const handleCatalogsToggle = () => {
    if (collapsed) {
      setCollapsed(false);
      setCatalogsOpen(true);
      return;
    }
    setCatalogsOpen((v) => !v);
  };

  const catalogs = [
    { to: '/projects', label: t('projects.list') },
    { to: '/catalogs/criteria', label: t('projects.criteria') },
    { to: '/catalogs/gate', label: t('projects.gate') }
  ];

  return (
    <main className={`dashboard${collapsed ? ' is-collapsed' : ''}`}>
      <aside className={`sidebar${collapsed ? ' collapsed' : ''}`}>
        <button
          type="button"
          className="sidebar-toggle"
          aria-label={collapsed ? t('nav.expand') : t('nav.collapse')}
          onClick={() => setCollapsed((v) => !v)}
        >
          {collapsed ? <ChevronRightIcon /> : <ChevronLeftIcon />}
        </button>
        <div className="brand-lockup">
          <span className="logo-mark">
            <img src={`${A}/47c8a.png`} alt="TEC emblem" />
            <span>API</span>
          </span>
          {!collapsed && (
            <div>
              <strong>TEC</strong>
              <p>{t('brand.line1')}</p>
            </div>
          )}
        </div>
        <nav>
          <ul>
            <li>
              <NavLink to="/" end className={({ isActive }) => (isActive ? 'active' : '')} title={t('nav.overview')}>
                {({ isActive }) => (
                  <>
                    <img src={`${A}/5443f.svg`} alt="" />
                    {!collapsed && <span>{t('nav.overview')}</span>}
                    {!collapsed && isActive && <ChevronRightIcon className="nav-chevron" />}
                  </>
                )}
              </NavLink>
            </li>
            <li>
              <NavLink to="/history" className={({ isActive }) => (isActive ? 'active' : '')} title={t('nav.history')}>
                {({ isActive }) => (
                  <>
                    <ClipboardDocumentListIcon className="nav-icon" />
                    {!collapsed && <span>{t('nav.history')}</span>}
                    {!collapsed && isActive && <ChevronRightIcon className="nav-chevron" />}
                  </>
                )}
              </NavLink>
            </li>
            <li className="nav-group">
              <button
                type="button"
                className={`nav-group-toggle${catalogsActive ? ' active' : ''}${catalogsOpen ? ' open' : ''}`}
                title={t('nav.catalogs')}
                aria-expanded={catalogsOpen}
                onClick={handleCatalogsToggle}
              >
                <img src={`${A}/cd1ac.svg`} alt="" />
                {!collapsed && <span>{t('nav.catalogs')}</span>}
                {!collapsed && <ChevronDownIcon className="nav-chevron" />}
              </button>
              {!collapsed && catalogsOpen && (
                <ul className="sidebar-subnav">
                  {catalogs.map((item) => (
                    <li key={item.to}>
                      <NavLink
                        to={item.to}
                        className={({ isActive }) => (isActive ? 'active' : '')}
                        title={item.label}
                      >
                        {item.label}
                      </NavLink>
                    </li>
                  ))}
                </ul>
              )}
            </li>
          </ul>
        </nav>
        <button
          className="logout-button"
          type="button"
          title={t('nav.logout')}
          aria-label={t('nav.logout')}
          onClick={() => { dispatch(logout()); navigate('/login'); }}
        >
          <span className="logout-icon">
            <img src={`${A}/f055b.svg`} alt="" />
          </span>
        </button>
      </aside>
      <section className="workspace">
        <Outlet />
      </section>
      <NotificationContainer />
    </main>
  );
}
