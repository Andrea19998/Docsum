import { useState } from 'react';
import { Link, Navigate, useSearchParams } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import EmailField from '../auth/EmailField.tsx';
import GoogleSignIn from '../auth/GoogleSignIn.tsx';
import PasswordField from '../auth/PasswordField.tsx';
import TermsNote from '../auth/TermsNote.tsx';
import styles from '../auth/Auth.module.css';
import { isEmailNotConfirmed, useAuth, useLogin, useSendLink } from '../auth/useAuth.ts';

const EXTERNAL_ERRORS: Record<string, string> = {
    google_failed: 'Google sign-in was cancelled or did not complete. Please try again.',
    google_unverified: 'Your Google account has no verified email address, so we cannot use it to sign in.',
};

function LoginPage() {
    const { user } = useAuth();
    const [searchParams] = useSearchParams();
    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');

    const login = useLogin();
    const resend = useSendLink('confirm');

    if (user) return <Navigate to="/" replace />;

    const externalError = EXTERNAL_ERRORS[searchParams.get('error') ?? ''];
    const notConfirmed = isEmailNotConfirmed(login.error);

    const handleSubmit = (e: React.FormEvent<HTMLFormElement>) => {
        e.preventDefault();
        resend.reset();
        login.mutate({ email, password });
    };

    return (
        <AuthLayout
            title="Welcome back"
            subtitle="Sign in to your library."
            footer={<>New to Docsum? <Link to="/register">Create an account</Link></>}
        >
            {externalError && !login.isError && <div className={styles.error} role="alert">{externalError}</div>}

            <GoogleSignIn />

            <form className={styles.form} onSubmit={handleSubmit}>
                {login.isError && (
                    <div className={styles.error} role="alert">
                        {login.error.message}
                        {notConfirmed && (
                            <>
                                {' '}
                                {resend.isSuccess ? (
                                    <strong>New link sent.</strong>
                                ) : (
                                    <button
                                        type="button"
                                        className={styles.linkButton}
                                        onClick={() => resend.mutate(email)}
                                        disabled={resend.isPending}
                                    >
                                        Send a new link
                                    </button>
                                )}
                            </>
                        )}
                    </div>
                )}

                <EmailField value={email} onChange={setEmail} autoFocus />
                <PasswordField label="Password" value={password} onChange={setPassword} autoComplete="current-password" />
                <Link className={styles.forgotLink} to="/forgot-password" state={{ email }}>Forgot password?</Link>

                <button className={styles.button} type="submit" disabled={login.isPending}>
                    {login.isPending ? 'Signing in…' : 'Sign in'}
                </button>
            </form>

            <TermsNote onlyWithGoogle />
        </AuthLayout>
    );
}

export default LoginPage;
