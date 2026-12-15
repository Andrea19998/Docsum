import { Link } from 'react-router-dom';
import styles from './Auth.module.css';
import { useAuthProviders } from './useAuth.ts';

/**
 * Shown wherever a click can create an account. On the sign-in page only "Continue with Google"
 * can do that, so there it appears only when Google is enabled.
 */
export default function TermsNote({ onlyWithGoogle = false }: { onlyWithGoogle?: boolean }) {
    const { data } = useAuthProviders();
    if (onlyWithGoogle && !data?.google) return null;

    return (
        <p className={styles.terms}>
            By continuing, you agree to the{' '}
            <Link to="/terms" target="_blank" rel="noopener">Terms</Link> and{' '}
            <Link to="/privacy" target="_blank" rel="noopener">Privacy Policy</Link>.
        </p>
    );
}
