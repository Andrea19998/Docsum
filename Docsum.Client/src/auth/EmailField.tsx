import { useId } from 'react';
import styles from './Auth.module.css';

type Props = { value: string; onChange: (value: string) => void; autoFocus?: boolean };

export default function EmailField({ value, onChange, autoFocus }: Props) {
    const id = useId();
    return (
        <div className={styles.field}>
            <label className={styles.label} htmlFor={id}>Email</label>
            <input
                id={id}
                className={styles.input}
                type="email"
                value={value}
                onChange={e => onChange(e.target.value)}
                autoComplete="email"
                autoCapitalize="none"
                spellCheck={false}
                maxLength={254}
                autoFocus={autoFocus}
                required
            />
        </div>
    );
}
