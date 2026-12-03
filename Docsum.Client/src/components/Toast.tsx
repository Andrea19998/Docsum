import { useEffect } from 'react';
import { X } from 'lucide-react';
import styles from './Toast.module.css';

export type ToastMessage = {
    id: number;
    tone: 'info' | 'success' | 'error';
    text: string;
    action?: { label: string; run: () => void };
};

const DURATION_MS: Record<ToastMessage['tone'], number | null> = {
    info: null,
    success: 6000,
    error: 10000,
};

export default function Toast({ toast, onDismiss }: { toast: ToastMessage | null; onDismiss: () => void }) {
    useEffect(() => {
        const duration = toast ? DURATION_MS[toast.tone] : null;
        if (duration === null) return;
        const timer = window.setTimeout(onDismiss, duration);
        return () => window.clearTimeout(timer);
    }, [toast, onDismiss]);

    return (
        <div className={styles.region} role="status" aria-live="polite">
            {toast && (
                <div key={toast.id} className={`${styles.toast} ${styles[toast.tone]}`}>
                    <span className={styles.text}>{toast.text}</span>
                    {toast.action && (
                        <button
                            type="button"
                            className={styles.action}
                            onClick={() => {
                                toast.action!.run();
                                onDismiss();
                            }}
                        >
                            {toast.action.label}
                        </button>
                    )}
                    <button type="button" className={styles.close} onClick={onDismiss} aria-label="Dismiss">
                        <X size={15} aria-hidden="true" />
                    </button>
                </div>
            )}
        </div>
    );
}
