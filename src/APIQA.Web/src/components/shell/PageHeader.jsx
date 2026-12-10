import { useLocation } from 'react-router-dom';
import LanguageSwitcher from '../LanguageSwitcher';
import UserMenu from '../UserMenu';
import ProjectSwitcher from './ProjectSwitcher';
import EndpointSelect from './EndpointSelect';

export default function PageHeader({ title, subtitle, children }) {
  const { pathname } = useLocation();
  const onHome = pathname === '/';

  return (
    <header className="dashboard-header">
      <div>
        {title && <h1>{title}</h1>}
        {subtitle && <p>{subtitle}</p>}
      </div>
      <div className="header-actions">
        {children}
        {onHome && <ProjectSwitcher />}
        {onHome && <EndpointSelect />}
        <LanguageSwitcher />
        <UserMenu />
      </div>
    </header>
  );
}
