import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { createBrowserRouter, RouterProvider } from 'react-router-dom';
// Fonts are bundled (air-gapped network: nothing is loaded from the internet).
import '@fontsource/lexend/600.css';
import '@fontsource/source-sans-3/400.css';
import '@fontsource/source-sans-3/600.css';
import '@fontsource/source-sans-3/700.css';
import './styles.css';
import { App } from './App';
import { AuthProvider } from './auth/AuthContext';

// A data router (one catch-all route; the pages are still the <Routes> in App) so that leaving a form with unsaved
// changes can be stopped, the browser's Back button included (useBlocker in <LeaveConfirm/>).
const router = createBrowserRouter([{ path: '*', element: <AuthProvider><App /></AuthProvider> }]);

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <RouterProvider router={router} />
  </StrictMode>
);
