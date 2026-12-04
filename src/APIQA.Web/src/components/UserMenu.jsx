import { useEffect, useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { useDispatch, useSelector } from 'react-redux';
import { ArrowRightStartOnRectangleIcon, Cog6ToothIcon, UserIcon } from '@heroicons/react/24/outline';
import { logout } from '../store/authSlice';
import { useLocale } from '../i18n/LocaleContext';

export default function UserMenu() {
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const { t, lang } = useLocale();
  const { displayName, username, role, shortNameRu, shortNameKz } = useSelector((s) => s.auth);
  const [open, setOpen] = useState(false);
  const rootRef = useRef(null);
  const shortName = lang === 'KZ' ? (shortNameKz || shortNameRu) : shortNameRu;
  const legacyShort = {
    'Мужикпаев Шарип Александрович': 'Мужикпаев Ш.А.',
    'Асанхан Алимхан Айвазханулы': 'Асанхан А.А.'
  };
  const name = shortName || legacyShort[displayName] || username || t('profile.user');
  const roleLabel = t(`profile.roles.${role}`);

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

  const handleLogout = () => {
    dispatch(logout());
    navigate('/login');
  };

  return (
    <div className="user-menu" ref={rootRef}>
      <button
        type="button"
        className="user-menu-trigger"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((v) => !v)}
      >
        <span className="user-avatar">
          <UserIcon />
        </span>
        <span className="user-menu-meta">
          <span className="user-menu-name">{name}</span>
          {role && <span className="user-menu-role">{roleLabel}</span>}
        </span>
      </button>
      {open && (
        <ul className="user-menu-dropdown" role="menu">
          <li>
            <Link to="/profile" role="menuitem" onClick={() => setOpen(false)}>
              <Cog6ToothIcon />
              {t('profile.settings')}
            </Link>
          </li>
          <li className="user-menu-divider" aria-hidden="true" />
          <li>
            <button type="button" role="menuitem" onClick={handleLogout}>
              <ArrowRightStartOnRectangleIcon />
              {t('nav.logout')}
            </button>
          </li>
        </ul>
      )}
    </div>
  );
}
