import { createContext, useCallback, useContext, useMemo, useRef, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import type { DocumentListItem } from '../documents/types.ts';
import { useMoveDocument, useUploadDocument } from '../documents/useDocuments.ts';
import type { Folder } from '../folders/types.ts';

export const MAX_UPLOAD_BYTES = 10 * 1024 * 1024;

export type ToastMessage = {
    id: number;
    tone: 'info' | 'success' | 'error';
    text: string;
    action?: { label: string; run: () => void };
};

export type LibraryActions = {
    moveDocument: (id: number, folderId: number | null) => void;
    uploadFiles: (files: File[], folderId: number | null) => void;
    isUploading: boolean;
    folderName: (folderId: number | null) => string;
};

export const LibraryActionsContext = createContext<LibraryActions | null>(null);

export function useLibraryActions(): LibraryActions {
    const actions = useContext(LibraryActionsContext);
    if (!actions) throw new Error('useLibraryActions must be used inside LibraryLayout.');
    return actions;
}

const isPdf = (file: File) =>
    file.type === 'application/pdf' || file.name.toLowerCase().endsWith('.pdf');

const plural = (count: number, word: string) => `${count} ${word}${count === 1 ? '' : 's'}`;

/** Owns move/upload behaviour and its feedback; LibraryLayout provides it to the whole library. */
export function useLibraryActionsState(folders: Folder[]) {
    const queryClient = useQueryClient();
    const move = useMoveDocument();
    const upload = useUploadDocument();

    const [toast, setToast] = useState<ToastMessage | null>(null);
    const [uploading, setUploading] = useState(0);
    const nextToastId = useRef(1);

    const showToast = useCallback((message: Omit<ToastMessage, 'id'>) => {
        setToast({ ...message, id: nextToastId.current++ });
    }, []);
    const dismissToast = useCallback(() => setToast(null), []);

    const folderName = useCallback(
        (folderId: number | null) =>
            folderId === null
                ? 'All documents'
                : folders.find((f) => f.id === folderId)?.name ?? 'folder',
        [folders],
    );

    const { mutate: mutateMove } = move;
    const moveDocument = useCallback((id: number, folderId: number | null) => {
        const documents = queryClient.getQueryData<DocumentListItem[]>(['documents']) ?? [];
        const document = documents.find((d) => d.id === id);
        if (!document || document.folderId === folderId) return;

        const previousFolderId = document.folderId;
        mutateMove({ id, folderId }, {
            onSuccess: () => showToast({
                tone: 'success',
                text: `Moved "${document.fileName}" to ${folderName(folderId)}.`,
                action: {
                    label: 'Undo',
                    run: () => mutateMove({ id, folderId: previousFolderId }, {
                        onSuccess: () => showToast({
                            tone: 'info',
                            text: `Moved "${document.fileName}" back to ${folderName(previousFolderId)}.`,
                        }),
                        onError: (error) => showToast({ tone: 'error', text: `Could not undo: ${error.message}` }),
                    }),
                },
            }),
            onError: (error) => showToast({
                tone: 'error',
                text: `Could not move "${document.fileName}": ${error.message}`,
            }),
        });
    }, [queryClient, mutateMove, showToast, folderName]);

    const { mutateAsync: uploadAsync } = upload;
    const uploadFiles = useCallback((files: File[], folderId: number | null) => {
        const skipped: string[] = [];
        const accepted = files.filter((file) => {
            if (!isPdf(file)) skipped.push(`${file.name} (not a PDF)`);
            else if (file.size > MAX_UPLOAD_BYTES) skipped.push(`${file.name} (larger than 10 MB)`);
            else return true;
            return false;
        });

        const target = folderName(folderId);
        const skippedText = skipped.length ? ` Skipped: ${skipped.join(', ')}.` : '';

        if (accepted.length === 0) {
            showToast({ tone: 'error', text: `Nothing uploaded.${skippedText}` });
            return;
        }

        showToast({ tone: 'info', text: `Uploading ${plural(accepted.length, 'file')} to ${target}...` });
        setUploading((n) => n + 1);

        void (async () => {
            const failed: string[] = [];
            // One at a time keeps the server's processing queue and error messages simple.
            for (const file of accepted) {
                try {
                    await uploadAsync({ file, folderId });
                } catch (error) {
                    failed.push(`${file.name} (${error instanceof Error ? error.message : 'upload failed'})`);
                }
            }
            setUploading((n) => n - 1);

            const uploaded = accepted.length - failed.length;
            const failedText = failed.length ? ` Failed: ${failed.join(', ')}.` : '';
            showToast(uploaded > 0
                ? {
                    tone: failed.length || skipped.length ? 'error' : 'success',
                    text: `Uploaded ${plural(uploaded, 'file')} to ${target}. Processing...${failedText}${skippedText}`,
                }
                : { tone: 'error', text: `Upload failed.${failedText}${skippedText}` });
        })();
    }, [uploadAsync, showToast, folderName]);

    const actions = useMemo<LibraryActions>(() => ({
        moveDocument,
        uploadFiles,
        isUploading: uploading > 0,
        folderName,
    }), [moveDocument, uploadFiles, uploading, folderName]);

    return { actions, toast, dismissToast };
}
