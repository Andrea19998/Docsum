import { useState } from 'react';
import { Link, useLocation } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import CheckInbox from '../auth/CheckInbox.tsx';
import EmailField from '../auth/EmailField.tsx';
import styles from '../auth/Auth.module.css';
import { useSendLink } from '../auth/useAuth.ts';

function ForgotPasswordPage() {
    const location = useLocation();
    const [email, setEmail] = useState((location.state as { email?: string } | null)?.email ?? '');
    const send = useSendLink('reset');

    if (send.isSuccess) return <CheckInbox email={email.trim()} kind="reset" />;

    return (
        <AuthLayout
            title="Forgot your password?"
            subtitle="Enter your email and we'll send you a link to choose a new one."
            footer={<Link to="/login">Back to sign in</Link>}
        >
            <form
                className={styles.form}
                onSubmit={e => {
                    e.preventDefault();
                    send.mutate(email);
                }}
            >
                {send.isError && <div className={styles.error} role="alert">{send.error.message}</div>}
                <EmailField value={email} onChange={setEmail} autoFocus />
                <button className={styles.button} type="submit" disabled={send.isPending}>
                    {send.isPending ? 'Sending…' : 'Send link'}
                </button>
            </form>
        </AuthLayout>
    );
}

export default ForgotPasswordPage;
