'tsx' // (or .tsx)
'use client';
import { useEffect, useRef } from 'react';
import { Provider } from 'react-redux';
import { makeStore, AppStore } from './store';
import { setUser, type UserRole } from './slices/userSlice';

export default function ReduxProvider({ children }: { children: React.ReactNode }) {
  const storeRef = useRef<AppStore | null>(null);
  if (!storeRef.current) {
    storeRef.current = makeStore();
  }
  const store = storeRef.current;

  useEffect(() => {
    const token = localStorage.getItem('token');
    const id = localStorage.getItem('userId');
    if (!token || !id) return;

    const storedRole =
      localStorage.getItem('userChoice') ?? localStorage.getItem('userRole');
    const role: UserRole =
      storedRole === 'Admin' || storedRole === 'Owner' || storedRole === 'Tenant'
        ? storedRole
        : null;

    store.dispatch(
      setUser({
        id,
        name:
          localStorage.getItem('userName') ??
          localStorage.getItem('name') ??
          localStorage.getItem('fullName'),
        email: localStorage.getItem('userEmail'),
        role,
        userImage: localStorage.getItem('userImage'),
      })
    );
  }, [store]);

  return <Provider store={store}>{children}</Provider>;
}