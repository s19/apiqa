import { Navigate, Route, Routes, useLocation } from 'react-router-dom';
import { useSelector } from 'react-redux';
import LoginPage from './components/LoginPage';
import Layout from './components/Layout';
import Dashboard from './components/Dashboard/Dashboard';
import CriterionPage from './components/criteria/CriterionPage';
import ProjectsPage from './components/Projects/ProjectsPage';
import CriteriaCatalogPage from './components/Projects/CriteriaCatalogPage';
import GateCatalogPage from './components/Projects/GateCatalogPage';
import ProjectDetail from './components/ApiEndpoints/ProjectDetail';
import QualityReports from './components/QualityReports/QualityReports';
import ProfilePage from './components/Profile/ProfilePage';
import TestHistoryPage from './components/History/TestHistoryPage';
import { CriteriaVisibilityProvider } from './i18n/CriteriaVisibilityContext';
import { QualityProvider } from './hooks/useQualityContext';

function PrivateRoute({ children }) {
  const token = useSelector((s) => s.auth.token);
  const location = useLocation();
  const isDemo = new URLSearchParams(location.search).has('demo');
  return token || isDemo ? children : <Navigate to="/login" replace />;
}

export default function App() {
  return (
    <Routes>
      <Route path="/login" element={<LoginPage />} />
      <Route
        path="/"
        element={(
          <PrivateRoute>
            <CriteriaVisibilityProvider>
              <QualityProvider>
                <Layout />
              </QualityProvider>
            </CriteriaVisibilityProvider>
          </PrivateRoute>
        )}
      >
        <Route index element={<Dashboard />} />
        <Route path="history" element={<TestHistoryPage />} />
        <Route path="criteria" element={<CriterionPage />} />
        <Route path="criteria/:key" element={<CriterionPage />} />
        <Route path="performance" element={<Navigate to="/criteria/performance" replace />} />
        <Route path="reliability" element={<Navigate to="/criteria/reliability" replace />} />
        <Route path="projects" element={<ProjectsPage />} />
        <Route path="projects/:id" element={<ProjectDetail />} />
        <Route path="catalogs/criteria" element={<CriteriaCatalogPage />} />
        <Route path="catalogs/gate" element={<GateCatalogPage />} />
        <Route path="endpoints/:endpointId/quality" element={<QualityReports />} />
        <Route path="profile" element={<ProfilePage />} />
      </Route>
    </Routes>
  );
}
