import type { ReactNode } from 'react';
import styles from './Auth.module.css';

type Props = {
    title: string;
    subtitle?: ReactNode;
    icon?: ReactNode;
    footer?: ReactNode;
    children?: ReactNode;
};

export default function AuthLayout({ title, subtitle, icon, footer, children }: Props) {
    return (
        <main className={styles.page}>
            <div className={styles.card}>
                <header className={styles.header}>
                    <p className={styles.brand}>Docsum</p>
                    {icon && <div className={styles.centerIcon}>{icon}</div>}
                    <h1 className={styles.title}>{title}</h1>
                    {subtitle && <p className={styles.subtitle}>{subtitle}</p>}
                </header>
                {children}
                {footer && <p className={styles.footer}>{footer}</p>}
            </div>
        </main>
    );
}
