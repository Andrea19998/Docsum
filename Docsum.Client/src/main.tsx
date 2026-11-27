import { createRoot } from 'react-dom/client';
import './index.css';
import App from './App.tsx';
import { RouterProvider, createBrowserRouter } from "react-router-dom";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { LoginPage, RegisterPage, LibraryHomePage, ErrorPage } from "./Pages";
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
            {
                element: <ProtectedRoute />,
                children: [
                    {
                        element: <LibraryLayout />,
                        children: [
                            { index: true, element: <LibraryHomePage /> },
                            {
                                // Markdown rendering is only needed here, so keep it out of the main bundle.
                                path: 'documents/:id',
                                lazy: async () => ({
                                    Component: (await import('./Pages/DocumentPage.tsx')).default,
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
