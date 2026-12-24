import { MailCheck } from 'lucide-react';
import { useEffect, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import AuthLayout from './AuthLayout.tsx';
import styles from './Auth.module.css';
import { useSendLink, type EmailLinkKind } from './useAuth.ts';

const RESEND_COOLDOWN_SECONDS = 30;

const SUBTITLES: Record<EmailLinkKind, (email: string) => ReactNode> = {
    confirm: (email) => (
        <>We've sent a link to <strong>{email}</strong>. Open it to finish signing up. It expires in 24 hours.</>
    ),
    reset: (email) => (
        <>If there's an account for <strong>{email}</strong>, we've sent a link to choose a new password. It expires in 1 hour.</>
    ),
};

export default function CheckInbox({ email, kind }: { email: string; kind: EmailLinkKind }) {
    const resend = useSendLink(kind);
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
            subtitle={SUBTITLES[kind](email)}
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
