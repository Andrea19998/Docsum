import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useLocation, useNavigate } from 'react-router-dom';
import { api, ApiError } from '../api/http.ts';

export type CurrentUser = { email: string };
type Credentials = { email: string; password: string };
type Message = { message: string };

export const MIN_PASSWORD_LENGTH = 15;
export const MAX_PASSWORD_LENGTH = 64;

const json = (body: unknown): RequestInit => ({
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
});

async function fetchMe(): Promise<CurrentUser | null> {
    try {
        return await api<CurrentUser>('/api/auth/me');
    } catch (e) {
        if (e instanceof ApiError && e.status === 401) return null;
        throw e;
    }
}

export function useAuth() {
    const { data, isLoading, isError } = useQuery({
        queryKey: ['me'],
        queryFn: fetchMe,
        retry: false,
        staleTime: 5 * 60 * 1000,
    });
    return { user: data ?? null, isLoading, isError };
}

export function useAuthProviders() {
    return useQuery({
        queryKey: ['auth-providers'],
        queryFn: () => api<{ google: boolean }>('/api/auth/providers'),
        staleTime: Infinity,
        retry: false,
    });
}

function useFinishSignIn() {
    const queryClient = useQueryClient();
    const navigate = useNavigate();
    const location = useLocation();
    const from = (location.state as { from?: { pathname?: string } } | null)?.from?.pathname;

    return async () => {
        queryClient.removeQueries({ type: 'inactive' });
        await queryClient.invalidateQueries({ queryKey: ['me'] });
        navigate(from && from !== '/login' ? from : '/', { replace: true });
    };
}

export function useLogin() {
    const finish = useFinishSignIn();
    return useMutation({
        mutationFn: (data: Credentials) => api<CurrentUser>('/api/auth/login', json(data)),
        onSuccess: finish,
    });
}

export const isEmailNotConfirmed = (error: unknown) => error instanceof ApiError && error.status === 403;

export function useRegister() {
    return useMutation({
        mutationFn: (data: Credentials) => api<Message>('/api/auth/register', json(data)),
    });
}

export type EmailLinkKind = 'confirm' | 'reset';

const SEND_LINK_PATHS: Record<EmailLinkKind, string> = {
    confirm: '/api/auth/resend-verification',
    reset: '/api/auth/forgot-password',
};

export function useSendLink(kind: EmailLinkKind) {
    return useMutation({
        mutationFn: (email: string) => api<Message>(SEND_LINK_PATHS[kind], json({ email })),
    });
}

export function useResetPassword() {
    const finish = useFinishSignIn();
    return useMutation({
        mutationFn: (data: { token: string; password: string }) =>
            api<CurrentUser>('/api/auth/reset-password', json(data)),
        onSuccess: finish,
    });
}

export const isInvalidLink = (error: unknown) => error instanceof ApiError && error.status === 410;

export function useVerifyEmail() {
    const finish = useFinishSignIn();
    return useMutation({
        mutationFn: (token: string) => api<CurrentUser>('/api/auth/verify-email', json({ token })),
        onSuccess: finish,
    });
}

export const isAlreadyConfirmed = (error: unknown) => error instanceof ApiError && error.status === 409;

export function useLogout() {
    const queryClient = useQueryClient();
    const navigate = useNavigate();

    return useMutation({
        mutationFn: () => api<void>('/api/auth/logout', { method: 'POST' }),
        onSuccess: () => {
            queryClient.setQueryData(['me'], null);
            navigate('/login');
        },
    });
}
