import { useState } from 'react';
import { useDispatch, useSelector } from 'react-redux';
import { Navigate } from 'react-router-dom';
import { login } from '../store/authSlice';
import { useLocale } from '../i18n/LocaleContext';
import LanguageSwitcher from './LanguageSwitcher';

const A = '/assets';

export default function LoginPage() {
  const [username, setUsername] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [remember, setRemember] = useState(true);
  const dispatch = useDispatch();
  const { token, status, error } = useSelector((s) => s.auth);
  const { t } = useLocale();

  if (token) return <Navigate to="/" replace />;

  const handleSubmit = (e) => {
    e.preventDefault();
    dispatch(login({ username, password }));
  };

  return (
    <main className="login-page">
      <section className="security-panel">
        <div className="security-rings" aria-hidden="true">
          <span />
          <span />
          <span />
          <span />
        </div>
        <span className="logo-mark security-logo">
          <img src={`${A}/47c8a.png`} alt="TEC emblem" />
          <span>API</span>
        </span>
        <div className="security-brand">
          <h2>{t('brand.title')}</h2>
          <p>{t('brand.full')}</p>
        </div>
      </section>

      <section className="auth-panel">
        <LanguageSwitcher />

        <form className="login-form" onSubmit={handleSubmit}>
          <header>
            <h1>{t('login.welcome')}</h1>
            <p>{t('login.hint')}</p>
          </header>

          <div className="field">
            <label htmlFor="email">{t('login.email')}</label>
            <div className="input-row">
              <img src={`${A}/97ebd.svg`} alt="" />
              <input
                id="email"
                type="text"
                autoComplete="username"
                placeholder="name@example.com"
                value={username}
                onChange={(e) => setUsername(e.target.value)}
                required
              />
            </div>
          </div>
          <div className="field">
            <label htmlFor="password">{t('login.password')}</label>
            <div className="input-row">
              <img src={`${A}/2be7f.svg`} alt="" />
              <input
                id="password"
                type={showPassword ? 'text' : 'password'}
                autoComplete="current-password"
                value={password}
                onChange={(e) => setPassword(e.target.value)}
                required
              />
              <button
                className="icon-button"
                type="button"
                onClick={() => setShowPassword((v) => !v)}
                aria-label={t('login.showPassword')}
              >
                <img src={`${A}/bf920.svg`} alt="" />
              </button>
            </div>
          </div>

          {error && <p className="login-error">{error}</p>}

          <div className="form-options">
            <label className="remember">
              <input
                type="checkbox"
                checked={remember}
                onChange={(e) => setRemember(e.target.checked)}
              />
              <span>
                <img src={`${A}/f6f5a.svg`} alt="" />
              </span>
              {t('login.remember')}
            </label>
            <button type="button" className="link-button">
              {t('login.forgot')}
            </button>
          </div>

          <button className="login-button" type="submit" disabled={status === 'loading'}>
            {status === 'loading' ? t('login.submitting') : t('login.submit')}
          </button>
        </form>

        <footer className="auth-footer">{t('login.footer')}</footer>
      </section>
    </main>
  );
}
