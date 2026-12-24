import { useState } from 'react';
import { Link, Navigate } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import CheckInbox from '../auth/CheckInbox.tsx';
import EmailField from '../auth/EmailField.tsx';
import GoogleSignIn from '../auth/GoogleSignIn.tsx';
import NewPasswordField from '../auth/NewPasswordField.tsx';
import TermsNote from '../auth/TermsNote.tsx';
import styles from '../auth/Auth.module.css';
import { MIN_PASSWORD_LENGTH, useAuth, useRegister } from '../auth/useAuth.ts';

function RegisterPage() {
    const { user } = useAuth();
    const [email, setEmail] = useState('');
    const [password, setPassword] = useState('');
    const register = useRegister();

    if (user) return <Navigate to="/" replace />;
    if (register.isSuccess) return <CheckInbox email={email.trim()} kind="confirm" />;

    const longEnough = password.length >= MIN_PASSWORD_LENGTH;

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
                <NewPasswordField label="Password" value={password} onChange={setPassword} />

                <button className={styles.button} type="submit" disabled={!longEnough || register.isPending}>
                    {register.isPending ? 'Creating account…' : 'Create account'}
                </button>
            </form>

            <TermsNote />
        </AuthLayout>
    );
}

export default RegisterPage;
