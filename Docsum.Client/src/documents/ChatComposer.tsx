import { FileText, Paperclip, X } from 'lucide-react';
import { useEffect, useRef, useState } from 'react';
import styles from './ChatComposer.module.css';
import { CHAT_FILE_TYPES, MAX_CHAT_FILES, prepareChatFile } from './prepareChatFile.ts';

type Attached = { id: number; file: File; previewUrl: string | null };

type Props = {
    disabled: boolean;
    pending: boolean;
    placeholder: string;
    onSend: (question: string, files: File[]) => Promise<unknown>;
};

export default function ChatComposer({ disabled, pending, placeholder, onSend }: Props) {
    const [question, setQuestion] = useState('');
    const [attached, setAttached] = useState<Attached[]>([]);
    const [preparing, setPreparing] = useState(false);
    const [error, setError] = useState<string | null>(null);
    const fileInput = useRef<HTMLInputElement>(null);
    const nextId = useRef(0);
    const previews = useRef(new Set<string>());

    const locked = disabled || pending;
    const canAttach = !locked && !preparing && attached.length < MAX_CHAT_FILES;

    useEffect(() => {
        const urls = previews.current;
        return () => {
            urls.forEach((url) => URL.revokeObjectURL(url));
            urls.clear();
        };
    }, []);

    const releasePreview = (url: string | null) => {
        if (!url) return;
        URL.revokeObjectURL(url);
        previews.current.delete(url);
    };

    const attach = async (files: File[]) => {
        if (files.length === 0 || !canAttach) return;

        const free = MAX_CHAT_FILES - attached.length;
        setError(files.length > free ? `You can attach up to ${MAX_CHAT_FILES} files per question.` : null);
        setPreparing(true);
        for (const original of files.slice(0, free)) {
            try {
                const file = await prepareChatFile(original);
                const id = nextId.current++;
                const previewUrl = file.type.startsWith('image/') ? URL.createObjectURL(file) : null;
                if (previewUrl) previews.current.add(previewUrl);
                setAttached((current) => [...current, { id, file, previewUrl }]);
            } catch (e) {
                setError(e instanceof Error ? e.message : 'That file could not be attached.');
            }
        }
        setPreparing(false);
    };

    const remove = (item: Attached) => {
        releasePreview(item.previewUrl);
        setAttached((current) => current.filter((a) => a.id !== item.id));
        setError(null);
    };

    const send = async () => {
        const trimmed = question.trim();
        if (!trimmed || locked || preparing) return;

        try {
            await onSend(trimmed, attached.map((a) => a.file));
        } catch {
            return;
        }
        attached.forEach((a) => releasePreview(a.previewUrl));
        setAttached([]);
        setQuestion('');
        setError(null);
    };

    return (
        <form
            className={styles.composer}
            onSubmit={(e) => {
                e.preventDefault();
                void send();
            }}
        >
            {attached.length > 0 && (
                <ul className={styles.files}>
                    {attached.map((item) => (
                        <li key={item.id} className={styles.file}>
                            {item.previewUrl
                                ? <img src={item.previewUrl} alt="" className={styles.preview} />
                                : (
                                    <>
                                        <FileText size={18} aria-hidden="true" />
                                        <span className={styles.fileName}>{item.file.name}</span>
                                    </>
                                )}
                            <button
                                type="button"
                                className={styles.remove}
                                aria-label={`Remove ${item.file.name}`}
                                disabled={pending}
                                onClick={() => remove(item)}
                            >
                                <X size={14} aria-hidden="true" />
                            </button>
                        </li>
                    ))}
                </ul>
            )}

            {error && <p className={styles.error} role="alert">{error}</p>}

            <div className={styles.row}>
                <input
                    ref={fileInput}
                    type="file"
                    hidden
                    multiple
                    accept={CHAT_FILE_TYPES}
                    onChange={(e) => {
                        void attach([...(e.target.files ?? [])]);
                        e.target.value = '';
                    }}
                />
                <button
                    type="button"
                    className={styles.attachButton}
                    title="Attach a photo or PDF"
                    aria-label="Attach a photo or PDF"
                    disabled={!canAttach}
                    onClick={() => fileInput.current?.click()}
                >
                    <Paperclip size={18} aria-hidden="true" />
                </button>
                <textarea
                    value={question}
                    rows={2}
                    maxLength={2000}
                    aria-label="Your question"
                    placeholder={attached.length > 0 ? 'What would you like to know about it?' : placeholder}
                    disabled={locked}
                    onChange={(e) => setQuestion(e.target.value)}
                    onPaste={(e) => {
                        const files = [...e.clipboardData.files];
                        if (files.length === 0 || e.clipboardData.getData('text/plain')) return;
                        e.preventDefault();
                        void attach(files);
                    }}
                    onKeyDown={(e) => {
                        if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) {
                            e.preventDefault();
                            void send();
                        }
                    }}
                />
                <button
                    type="submit"
                    className={styles.sendButton}
                    disabled={locked || preparing || !question.trim()}
                >
                    {pending ? 'Sending...' : 'Send'}
                </button>
            </div>
        </form>
    );
}
