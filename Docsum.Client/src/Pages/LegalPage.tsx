import { FileText } from 'lucide-react';
import { Link } from 'react-router-dom';
import AuthLayout from '../auth/AuthLayout.tsx';

const TITLES = { terms: 'Terms of Service', privacy: 'Privacy Policy' } as const;

/** Placeholder until the real texts exist. They must be written before Docsum is opened to the public. */
function LegalPage({ kind }: { kind: keyof typeof TITLES }) {
    return (
        <AuthLayout
            icon={<FileText size={40} aria-hidden="true" />}
            title={TITLES[kind]}
            subtitle="Docsum is still in development, and this page has not been written yet."
            footer={<Link to="/login">Back to sign in</Link>}
        />
    );
}

export default LegalPage;
