import { Check } from 'lucide-react';
import styles from './Auth.module.css';
import PasswordField from './PasswordField.tsx';
import { MAX_PASSWORD_LENGTH, MIN_PASSWORD_LENGTH } from './useAuth.ts';

type Props = { label: string; value: string; onChange: (value: string) => void };

export default function NewPasswordField({ label, value, onChange }: Props) {
    const remaining = MIN_PASSWORD_LENGTH - value.length;
    const longEnough = remaining <= 0;

    return (
        <PasswordField
            label={label}
            value={value}
            onChange={onChange}
            autoComplete="new-password"
            maxLength={MAX_PASSWORD_LENGTH}
            hint={
                <span className={longEnough ? `${styles.hint} ${styles.hintMet}` : styles.hint}>
                    {longEnough && <Check size={14} aria-hidden="true" />}
                    {longEnough
                        ? 'Long enough'
                        : value.length === 0
                            ? `At least ${MIN_PASSWORD_LENGTH} characters. A short sentence works well.`
                            : `${remaining} more character${remaining === 1 ? '' : 's'}`}
                </span>
            }
        />
    );
}
