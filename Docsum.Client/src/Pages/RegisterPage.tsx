import { Check } from 'lucide-react';
import { useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import CheckInbox from '../auth/CheckInbox.tsx';
import EmailField from '../auth/EmailField.tsx';
import GoogleSignIn from '../auth/GoogleSignIn.tsx';
import PasswordField from '../auth/PasswordField.tsx';
import TermsNote from '../auth/TermsNote.tsx';
import styles from '../auth/Auth.module.css';
import { MAX_PASSWORD_LENGTH, MIN_PASSWORD_LENGTH, useAuth, useRegister } from '../auth/useAuth.ts';

function RegisterPage() {
    const { user } = useAuth();
    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const register = useRegister();

    if (user) return <Navigate to="/" replace />;
    if (register.isSuccess) return <CheckInbox email={email.trim()} />;

    const longEnough = password.length >= MIN_PASSWORD_LENGTH;
    const remaining = MIN_PASSWORD_LENGTH - password.length;

    const handleSubmit = (e: React.FormEvent<HTMLFormElement>) => {
        e.preventDefault();
        if (!longEnough) return;
        register.mutate({ email, password });
    };

    return (
        <AuthLayout
            title="Create your account"
            subtitle="Upload documents and get AI summaries."
            footer={<>Already have an account? <Link to="/login">Sign in</Link></>}
        >
            <GoogleSignIn />

            <form className={styles.form} onSubmit={handleSubmit}>
                {register.isError && <div className={styles.error} role="alert">{register.error.message}</div>}

                <EmailField value={email} onChange={setEmail} autoFocus />
                <PasswordField
                    label="Password"
                    value={password}
                    onChange={setPassword}
                    autoComplete="new-password"
                    maxLength={MAX_PASSWORD_LENGTH}
                    hint={
                        <span className={longEnough ? `${styles.hint} ${styles.hintMet}` : styles.hint}>
                            {longEnough && <Check size={14} aria-hidden="true" />}
                            {longEnough
                                ? 'Long enough'
                                : password.length === 0
                                    ? `At least ${MIN_PASSWORD_LENGTH} characters. A short sentence works well.`
                                    : `${remaining} more character${remaining === 1 ? '' : 's'}`}
                        </span>
                    }
                />

                <button className={styles.button} type="submit" disabled={!longEnough || register.isPending}>
                    {register.isPending ? 'Creating account…' : 'Create account'}
                </button>
            </form>

            <TermsNote />
        </AuthLayout>
    );
}

export default RegisterPage;
