import { useEffect } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import { platform } from '../../platform';
import { backFallback } from '../../shared/navigation';
export function useTelegramBack() {
  const location = useLocation(); const navigate = useNavigate();
  useEffect(() => platform.setBackHandler(location.pathname === '/' ? null : () => {
    if (Number(window.history.state?.idx) > 0) navigate(-1);
    else navigate(backFallback(location.pathname), { replace: true });
  }), [location.pathname, location.search, navigate]);
}
