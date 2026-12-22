import { useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ExternalLink, Eye, EyeOff, LoaderCircle, RotateCcw, ScanText, Trash2 } from 'lucide-react';
import Markdown from '../components/Markdown.tsx';
import AnswerPending from '../documents/AnswerPending.tsx';
import { documentFileUrl } from '../documents/api.ts';
import ChatComposer from '../documents/ChatComposer.tsx';
import MessageAttachments from '../documents/MessageAttachments.tsx';
import StatusBadge from '../documents/StatusBadge.tsx';
import {
    useAskDocument,
    useChatHistory,
    useDeleteDocument,
    useDocument,
    useReprocessDocument,
    useSummarizeDocument,
} from '../documents/useDocuments.ts';
import MoveToFolder from '../library/MoveToFolder.tsx';
import styles from './DocumentPage.module.css';

function formatDate(iso: string) {
    return new Intl.DateTimeFormat('de-DE', {
        dateStyle: 'long',
        timeStyle: 'short',
    }).format(new Date(iso));
}

function DocumentPage() {
    const id = Number(useParams().id);
    const navigate = useNavigate();

    const document = useDocument(id);
    const remove = useDeleteDocument();
    const history = useChatHistory(id);
    const ask = useAskDocument(id);
    const resummarize = useSummarizeDocument(id);
    const reprocess = useReprocessDocument(id);

    const [openLetters, setOpenLetters] = useState<number[]>([]);
    const showLetter = openLetters.includes(id);

    const doc = document.data;
    const canChat = doc?.status === 'Done';

    const toggleLetter = () =>
        setOpenLetters((open) =>
            open.includes(id) ? open.filter((letterId) => letterId !== id) : [...open, id]);

    const handleDelete = () => {
        if (!doc) return;
        if (!window.confirm(`Delete "${doc.fileName}"? This cannot be undone.`)) return;

        remove.mutate(doc.id, { onSuccess: () => navigate('/') });
    };

    if (!Number.isInteger(id) || id <= 0) {
        return (
            <div className={styles.page}>
                <p className={styles.error}>Invalid document id.</p>
            </div>
        );
    }

    return (
        <div className={showLetter ? `${styles.page} ${styles.withViewer}` : styles.page}>
            <nav className={styles.breadcrumb} aria-label="Breadcrumb">
                <Link to="/" className={styles.crumb}>Library</Link>
                {doc && (
                    <>
                        <span className={styles.separator} aria-hidden="true">/</span>
                        <span className={styles.current}>{doc.fileName}</span>
                    </>
                )}
            </nav>

            {document.isPending && <p className={styles.hint}>Loading...</p>}

            {document.isError && (
                <p className={styles.error}>
                    {document.error instanceof Error
                        ? document.error.message
                        : 'Could not load document.'}
                </p>
            )}

            {doc && (
                <>
                    <header className={styles.heading}>
                        <div className={styles.headingText}>
                            <div className={styles.titleRow}>
                                <h1 className={styles.title}>{doc.fileName}</h1>
                                <StatusBadge status={doc.status} />
                            </div>
                            <div className={styles.meta}>
                                <span>Uploaded {formatDate(doc.createdAt)}</span>
                                <span className={styles.metaDot} aria-hidden="true">·</span>
                                <MoveToFolder document={doc} variant="chip" />
                            </div>
                        </div>

                        <div className={styles.actions}>
                            <button
                                type="button"
                                className={`${styles.actionButton} ${styles.viewToggle}`}
                                aria-expanded={showLetter}
                                onClick={toggleLetter}
                            >
                                {showLetter
                                    ? <EyeOff size={15} aria-hidden="true" />
                                    : <Eye size={15} aria-hidden="true" />}
                                {showLetter ? 'Hide letter' : 'View letter'}
                            </button>
                            <a
                                href={documentFileUrl(doc.id)}
                                target="_blank"
                                rel="noopener"
                                className={styles.actionButton}
                            >
                                <ExternalLink size={15} aria-hidden="true" />
                                Open in new tab
                            </a>
                            <button
                                type="button"
                                className={styles.deleteButton}
                                onClick={handleDelete}
                                disabled={remove.isPending}
                            >
                                <Trash2 size={15} aria-hidden="true" />
                                {remove.isPending ? 'Deleting...' : 'Delete'}
                            </button>
                        </div>
                    </header>

                    {remove.isError && <p className={styles.error}>{remove.error.message}</p>}

                    <div className={showLetter ? styles.columns : undefined}>
                        {showLetter && (
                            <iframe
                                key={doc.id}
                                className={styles.viewer}
                                src={documentFileUrl(doc.id)}
                                title={`Letter ${doc.fileName}`}
                            />
                        )}

                        <div className={styles.content}>
                            {doc.status === 'Failed' && (
                                <div className={styles.failure}>
                                    <p>{doc.errorMessage ?? 'This document could not be processed.'}</p>
                                    <button
                                        type="button"
                                        className={styles.retryButton}
                                        disabled={reprocess.isPending}
                                        onClick={() => reprocess.mutate()}
                                    >
                                        <RotateCcw size={14} aria-hidden="true" />
                                        {reprocess.isPending ? 'Queuing...' : 'Try again'}
                                    </button>
                                </div>
                            )}
                            {reprocess.isError && <p className={styles.error}>{reprocess.error.message}</p>}

                            {doc.status === 'Done' && doc.visionPending && (
                                <p className={styles.ocrNote} role="status">
                                    <LoaderCircle size={15} className={styles.spin} aria-hidden="true" />
                                    Improving the text with AI. The summary below comes from a quick first reading
                                    of the scan; it updates here automatically in a few minutes.
                                </p>
                            )}

                            {doc.status === 'Done' && !doc.visionPending && doc.textSource !== 'PdfText' && (
                                <p className={styles.ocrNote}>
                                    <ScanText size={15} aria-hidden="true" />
                                    {doc.textSource === 'Vision'
                                        ? 'Text read by AI from a scan. Before relying on a name, amount, date or reference number, check it against the letter.'
                                        : 'Text recognised from a scan. Names, amounts and dates may occasionally be misread, so check them against the letter.'}
                                </p>
                            )}

                            <section className={`${styles.card} ${styles.summaryCard}`}>
                                <div className={styles.summaryHeader}>
                                    <h2 className={styles.cardTitle}>Summary</h2>
                                    {doc.status === 'Done' && (
                                        <button
                                            type="button"
                                            className={styles.summaryButton}
                                            disabled={resummarize.isPending}
                                            onClick={() => resummarize.mutate()}
                                        >
                                            {resummarize.isPending
                                                ? 'Generating...'
                                                : doc.summary ? 'Regenerate' : 'Generate summary'}
                                        </button>
                                    )}
                                </div>
                                {doc.status === 'Uploaded' || doc.status === 'Processing' ? (
                                    <p className={styles.hint}>
                                        Processing this letter. The summary will appear here shortly.
                                    </p>
                                ) : doc.summary ? (
                                    <Markdown className={styles.summary}>{doc.summary}</Markdown>
                                ) : (
                                    <p className={styles.hint}>
                                        {doc.status === 'Failed'
                                            ? 'No summary: the text of this letter could not be read.'
                                            : 'No summary yet. Generate one with the configured AI provider.'}
                                    </p>
                                )}
                                {resummarize.isError && (
                                    <p className={styles.error}>{resummarize.error.message}</p>
                                )}
                            </section>

                            <section className={`${styles.card} ${styles.chatCard}`}>
                                <h2 className={styles.cardTitle}>Ask about this letter</h2>

                                <div className={styles.chatLog}>
                                    {history.isPending && <p className={styles.hint}>Loading conversation...</p>}

                                    {history.isError && (
                                        <p className={styles.error}>
                                            {history.error instanceof Error
                                                ? history.error.message
                                                : 'Could not load the conversation.'}
                                        </p>
                                    )}

                                    {history.data?.length === 0 && !history.isPending && (
                                        <div className={styles.emptyChat}>
                                            <p className={styles.hint}>
                                                Ask a question and the answer will be grounded in this letter.
                                            </p>
                                            {canChat && (
                                                <div className={styles.suggestions}>
                                                    {['What do I need to do?', 'Is there a deadline?', 'How much do I have to pay?'].map((suggestion) => (
                                                        <button
                                                            key={suggestion}
                                                            type="button"
                                                            className={styles.suggestion}
                                                            disabled={ask.isPending}
                                                            onClick={() => ask.mutate({ question: suggestion, files: [] })}
                                                        >
                                                            {suggestion}
                                                        </button>
                                                    ))}
                                                </div>
                                            )}
                                        </div>
                                    )}

                                    {history.data?.map((message) => (
                                        <div
                                            key={message.id}
                                            className={message.role === 'user' ? styles.userMessage : styles.assistantMessage}
                                        >
                                            <MessageAttachments documentId={id} attachments={message.attachments} />
                                            {message.role === 'user'
                                                ? message.content
                                                : <Markdown>{message.content}</Markdown>}
                                        </div>
                                    ))}

                                    {ask.isPending && (
                                        <div className={styles.assistantMessage}>
                                            <span className={styles.thinking}>
                                                <AnswerPending readingFiles={ask.variables.files.length > 0} />
                                            </span>
                                        </div>
                                    )}
                                </div>

                                {ask.isError && <p className={styles.error}>{ask.error.message}</p>}

                                <ChatComposer
                                    key={id}
                                    disabled={!canChat}
                                    pending={ask.isPending}
                                    placeholder={canChat
                                        ? 'Ask about deadlines, amounts, or attach a form you need help with...'
                                        : doc.status === 'Failed'
                                            ? 'Chat is unavailable: this letter has no readable text.'
                                            : 'Waiting for the document to be processed...'}
                                    onSend={(question, files) => ask.mutateAsync({ question, files })}
                                />
                                <p className={styles.disclaimer}>
                                    Answers are AI-generated and not legal advice. The letter text and the files you attach are
                                    sent to the configured AI provider.
                                </p>
                            </section>
                        </div>
                    </div>
                </>
            )}
        </div>
    );
}

export default DocumentPage;
