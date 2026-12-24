import { CircleAlert } from 'lucide-react';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import NewPasswordField from '../auth/NewPasswordField.tsx';
import styles from '../auth/Auth.module.css';
import { isInvalidLink, MIN_PASSWORD_LENGTH, useResetPassword } from '../auth/useAuth.ts';

function ResetPasswordPage() {
    const [searchParams] = useSearchParams();
    const token = searchParams.get('token') ?? '';
    const [password, setPassword] = useState('');
    const reset = useResetPassword();

    if (!token || isInvalidLink(reset.error)) {
        return (
            <AuthLayout
                icon={<CircleAlert size={40} aria-hidden="true" />}
                title="That link didn't work"
                subtitle={reset.error?.message ?? 'This link is missing its code. Request a new one.'}
                footer={<Link to="/login">Back to sign in</Link>}
            >
                <Link className={`${styles.button} ${styles.buttonLink}`} to="/forgot-password">Request a new link</Link>
            </AuthLayout>
        );
    }

    const longEnough = password.length >= MIN_PASSWORD_LENGTH;

    return (
        <AuthLayout
            title="Choose a new password"
            subtitle="You'll be signed in here and signed out on all other devices."
            footer={<Link to="/login">Back to sign in</Link>}
        >
            <form
                className={styles.form}
                onSubmit={e => {
                    e.preventDefault();
                    if (longEnough) reset.mutate({ token, password });
                }}
            >
                {reset.isError && <div className={styles.error} role="alert">{reset.error.message}</div>}
                <NewPasswordField label="New password" value={password} onChange={setPassword} />
                <button className={styles.button} type="submit" disabled={!longEnough || reset.isPending}>
                    {reset.isPending ? 'Saving…' : 'Save and sign in'}
                </button>
            </form>
        </AuthLayout>
    );
}

export default ResetPasswordPage;
