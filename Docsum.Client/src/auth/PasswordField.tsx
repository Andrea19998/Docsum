import { Eye, EyeOff } from 'lucide-react';
import { useId, useState, type ReactNode } from 'react';
import styles from './Auth.module.css';

type Props = {
    label: string;
    value: string;
    onChange: (value: string) => void;
    /** "current-password" on sign-in, "new-password" on sign-up: tells password managers what to do. */
    autoComplete: 'current-password' | 'new-password';
    maxLength?: number;
    hint?: ReactNode;
};

export default function PasswordField({ label, value, onChange, autoComplete, maxLength, hint }: Props) {
    const id = useId();
    const [visible, setVisible] = useState(false);

    return (
        <div className={styles.field}>
            <label className={styles.label} htmlFor={id}>{label}</label>
            <div className={styles.passwordWrap}>
                <input
                    id={id}
                    className={styles.input}
                    type={visible ? 'text' : 'password'}
                    value={value}
                    onChange={e => onChange(e.target.value)}
                    autoComplete={autoComplete}
                    maxLength={maxLength}
                    aria-describedby={hint ? `${id}-hint` : undefined}
                    required
                />
                <button
                    type="button"
                    className={styles.reveal}
                    onClick={() => setVisible(v => !v)}
                    aria-label={visible ? 'Hide password' : 'Show password'}
                    aria-pressed={visible}
                >
                    {visible ? <EyeOff size={18} /> : <Eye size={18} />}
                </button>
            </div>
            {hint && <div id={`${id}-hint`}>{hint}</div>}
        </div>
    );
}
