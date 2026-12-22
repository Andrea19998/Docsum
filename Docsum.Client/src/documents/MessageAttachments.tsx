import { FileText } from 'lucide-react';
import { chatAttachmentUrl } from './api.ts';
import styles from './MessageAttachments.module.css';
import type { ChatAttachment } from './types.ts';

export default function MessageAttachments({ documentId, attachments }: {
    documentId: number;
    attachments: ChatAttachment[];
}) {
    if (attachments.length === 0) return null;

    return (
        <div className={styles.attachments}>
            {attachments.map((attachment) => {
                const url = chatAttachmentUrl(documentId, attachment.id);
                return (
                    <a
                        key={attachment.id}
                        href={url}
                        target="_blank"
                        rel="noopener"
                        className={styles.attachment}
                        title={`Open ${attachment.fileName}`}
                    >
                        {attachment.mediaType.startsWith('image/')
                            ? <img src={url} alt={attachment.fileName} loading="lazy" />
                            : <><FileText size={16} aria-hidden="true" /><span>{attachment.fileName}</span></>}
                    </a>
                );
            })}
        </div>
    );
}
