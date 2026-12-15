import { CircleAlert, LoaderCircle } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';
import CheckInbox from '../auth/CheckInbox.tsx';
import EmailField from '../auth/EmailField.tsx';
import styles from '../auth/Auth.module.css';
import { isAlreadyConfirmed, useResendVerification, useVerifyEmail } from '../auth/useAuth.ts';

/** Target of the link in the confirmation email. Confirms, signs in, and opens the library. */
function VerifyEmailPage() {
    const [searchParams] = useSearchParams();
    const token = searchParams.get('token') ?? '';
    const verify = useVerifyEmail();
    const { mutate } = verify;

    // A link works once. StrictMode runs effects twice in development, so guard against a second call.
    const sent = useRef(false);
    useEffect(() => {
        if (sent.current || !token) return;
        sent.current = true;
        mutate(token);
    }, [token, mutate]);

    if (!token) return <LinkProblem message="This link is missing its code. Request a new one below." />;

    if (verify.isError) {
        return isAlreadyConfirmed(verify.error) ? (
            <AuthLayout
                title="Already confirmed"
                subtitle="Your email is confirmed. Sign in to continue."
                footer={<Link to="/login">Go to sign in</Link>}
            />
        ) : (
            <LinkProblem message={verify.error.message} />
        );
    }

    return (
        <AuthLayout
            icon={<LoaderCircle size={40} aria-hidden="true" />}
            title="Confirming your email…"
            subtitle="This only takes a moment."
        />
    );
}

function LinkProblem({ message }: { message: string }) {
    const [email, setEmail] = useState('');
    const resend = useResendVerification();

    if (resend.isSuccess) return <CheckInbox email={email.trim()} />;

    return (
        <AuthLayout
            icon={<CircleAlert size={40} aria-hidden="true" />}
            title="That link didn't work"
            subtitle={message}
            footer={<Link to="/login">Back to sign in</Link>}
        >
            <form
                className={styles.form}
                onSubmit={e => {
                    e.preventDefault();
                    resend.mutate(email);
                }}
            >
                {resend.isError && <div className={styles.error} role="alert">{resend.error.message}</div>}
                <EmailField value={email} onChange={setEmail} />
                <button className={styles.button} type="submit" disabled={resend.isPending}>
                    {resend.isPending ? 'Sending…' : 'Send a new link'}
                </button>
            </form>
        </AuthLayout>
    );
}

export default VerifyEmailPage;
