import { MailCheck } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import AuthLayout from './AuthLayout.tsx';
import styles from './Auth.module.css';
import { useResendVerification } from './useAuth.ts';

const RESEND_COOLDOWN_SECONDS = 30;

/** Shown after sign-up. Deliberately identical whether or not the address already had an account. */
export default function CheckInbox({ email }: { email: string }) {
    const resend = useResendVerification();
    const [cooldown, setCooldown] = useState(RESEND_COOLDOWN_SECONDS);

    useEffect(() => {
        if (cooldown <= 0) return;
        const timer = setTimeout(() => setCooldown(c => c - 1), 1000);
        return () => clearTimeout(timer);
    }, [cooldown]);

    const handleResend = () => {
        resend.mutate(email, { onSuccess: () => setCooldown(RESEND_COOLDOWN_SECONDS) });
    };

    return (
        <AuthLayout
            icon={<MailCheck size={44} aria-hidden="true" />}
            title="Check your inbox"
            subtitle={<>We've sent a link to <strong>{email}</strong>. Open it to finish signing up. It expires in 24 hours.</>}
            footer={<Link to="/login">Back to sign in</Link>}
        >
            {resend.isError && <div className={styles.error} role="alert">{resend.error.message}</div>}
            {resend.isSuccess && cooldown > 0 && <div className={styles.info} role="status">Sent again.</div>}

            <p className={styles.footer}>
                No email? Check your spam folder, or{' '}
                <button
                    type="button"
                    className={styles.linkButton}
                    onClick={handleResend}
                    disabled={cooldown > 0 || resend.isPending}
                >
                    {cooldown > 0 ? `resend in ${cooldown}s` : 'send it again'}
                </button>
            </p>

            {import.meta.env.DEV && (
                <p className={styles.devNote}>
                    Dev mode: no mail server is configured, so the link is printed in the API log
                    (look for <code>EMAIL (not sent, dev mode)</code>).
                </p>
            )}
        </AuthLayout>
    );
}
