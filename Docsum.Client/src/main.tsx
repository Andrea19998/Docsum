import { createRoot } from 'react-dom/client';
import './index.css';
import App from './App.tsx';
import { RouterProvider, createBrowserRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { LoginPage, RegisterPage, VerifyEmailPage, ForgotPasswordPage, ResetPasswordPage, LibraryHomePage, ErrorPage, LegalPage } from "./pages";
import ProtectedRoute from './auth/ProtectedRoute';
import LibraryLayout from './layout/LibraryLayout.tsx';

const queryClient = new QueryClient();
const router = createBrowserRouter([
    {
        path: '/',
        element: <App />,
        errorElement: <ErrorPage />,
        children: [
            { path: 'login', element: <LoginPage /> },
            { path: 'register', element: <RegisterPage /> },
            { path: 'verify-email', element: <VerifyEmailPage /> },
            { path: 'forgot-password', element: <ForgotPasswordPage /> },
            { path: 'reset-password', element: <ResetPasswordPage /> },
            { path: 'terms', element: <LegalPage kind="terms" /> },
            { path: 'privacy', element: <LegalPage kind="privacy" /> },
            {
                element: <ProtectedRoute />,
                children: [
                    {
                        element: <LibraryLayout />,
                        children: [
                            { index: true, element: <LibraryHomePage /> },
                            {
                                path: 'documents/:id',
                                lazy: async () => ({
                                    Component: (await import('./pages/DocumentPage.tsx')).default,
                                }),
                            },
                        ],
                    },
                ],  
            },
        ],
    },
]);

createRoot(document.getElementById('root')!).render(
    <QueryClientProvider client={queryClient}>
        <RouterProvider router={router} />
    </QueryClientProvider>
)
