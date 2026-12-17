import { useEffect, useRef } from 'react';
import { useLocation, useNavigate } from 'react-router';
import { setSessionExpiredHandler } from '../../api/apiFetch';
import { signInPath, useRefreshSession } from './session';

/** When an API call finds the session gone (401), go sign in and come back to this page. */
export function SessionExpiryWatcher() {
  const navigate = useNavigate();
  const location = useLocation();
  const refreshSession = useRefreshSession();
  const current = useRef(location);

  useEffect(() => {
    current.current = location;
  }, [location]);

  useEffect(() => {
    setSessionExpiredHandler(() => {
      void refreshSession();
      void navigate(signInPath(current.current), { replace: true });
    });
    return () => {
      setSessionExpiredHandler(null);
    };
  }, [navigate, refreshSession]);

  return null;
}
