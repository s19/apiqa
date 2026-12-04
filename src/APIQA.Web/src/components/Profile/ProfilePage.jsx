import { UserIcon } from '@heroicons/react/24/outline';
import { useSelector } from 'react-redux';
import { useLocale } from '../../i18n/LocaleContext';
import PageHeader from '../shell/PageHeader';

export default function ProfilePage() {
  const { t, lang } = useLocale();
  const { displayName, username, role, fullNameRu, fullNameKz } = useSelector((s) => s.auth);
  const fullName = lang === 'KZ' ? (fullNameKz || fullNameRu) : (fullNameRu || displayName);
  const name = fullName || username || t('profile.user');
  const roleLabel = t(`profile.roles.${role}`);

  return (
    <div className="space-y-4">
      <PageHeader title={t('profile.title')} subtitle={t('profile.subtitle')} />
      <article className="profile-card">
        <div className="profile-card-head">
          <span className="user-avatar user-avatar-lg">
            <UserIcon />
          </span>
          <div>
            <strong>{name}</strong>
            <p>{roleLabel}</p>
          </div>
        </div>
        <dl className="profile-fields">
          <div>
            <dt>{t('profile.name')}</dt>
            <dd>{name}</dd>
          </div>
          <div>
            <dt>{t('profile.email')}</dt>
            <dd>{username || '—'}</dd>
          </div>
          <div>
            <dt>{t('profile.role')}</dt>
            <dd>{roleLabel}</dd>
          </div>
        </dl>
      </article>
    </div>
  );
}
