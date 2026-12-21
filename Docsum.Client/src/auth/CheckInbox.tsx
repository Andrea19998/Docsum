import { MailCheck } from 'lucide-react';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import AuthLayout from './AuthLayout.tsx';
import styles from './Auth.module.css';
import { useResendVerification } from './useAuth.ts';

const RESEND_COOLDOWN_SECONDS = 30;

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
        </AuthLayout>
    );
}
