export type DocumentStatus = 'Uploaded' | 'Processing' | 'Done' | 'Failed';

export type DocumentListItem = {
    id: number;
    fileName: string;
    folderId: number | null;
    status: DocumentStatus;
    createdAt: string;
};

/** "Ocr" and "Vision" mean the text was recognised from a scan and may contain errors. */
export type TextSource = 'PdfText' | 'Ocr' | 'Vision';

export type DocumentDetail = DocumentListItem & {
    summary: string | null;
    errorMessage: string | null;
    textSource: TextSource;
    /** A scan with quick OCR text that the AI vision model is still re-reading in the background. */
    visionPending: boolean;
};

export type ChatAttachment = {
    id: number;
    fileName: string;
    mediaType: string;
};

export type ChatRole = 'user' | 'assistant';

export type ChatMessage = {
    id: number;
    role: ChatRole;
    content: string;
    createdAt: string;
    attachments: ChatAttachment[];
};

export type ChatExchange = {
    user: ChatMessage;
    assistant: ChatMessage;
};
