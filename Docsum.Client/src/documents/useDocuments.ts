import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
    askDocument,
    deleteDocument,
    getChatHistory,
    getDocument,
    listDocuments,
    moveDocument,
    reprocessDocument,
    summarizeDocument,
    uploadDocument,
} from './api.ts';
import type { DocumentDetail, DocumentListItem } from './types.ts';

const documentsKey = ['documents'] as const;

export function useDocuments() {
    return useQuery({
        queryKey: documentsKey,
        queryFn: listDocuments,
        retry: false,
        // Keep the sidebar in sync while documents are being processed.
        refetchInterval: (query) => {
            const docs = query.state.data;
            if (!docs) return false;
            return docs.some((d) => d.status === 'Uploaded' || d.status === 'Processing')
                ? 2000
                : false;
        },
    });
}

export function useDocument(id: number) {
    return useQuery({
        queryKey: ['documents', id],
        queryFn: () => getDocument(id),
        enabled: Number.isInteger(id) && id > 0,
        retry: false,
        refetchInterval: (query) => {
            const status = query.state.data?.status;
            return status === 'Uploaded' || status === 'Processing' ? 2000 : false;
        },
    });
}

export function useUploadDocument() {
    const queryClient = useQueryClient();

    return useMutation({
        mutationFn: ({ file, folderId }: { file: File; folderId: number | null }) =>
            uploadDocument(file, folderId),
        onSuccess: () => queryClient.invalidateQueries({ queryKey: documentsKey }),
    });
}

type MoveVariables = { id: number; folderId: number | null };
type MoveSnapshot = { list?: DocumentListItem[]; detail?: DocumentDetail };

/** Moves are applied to the cache immediately so drag & drop feels instant; errors roll back. */
export function useMoveDocument() {
    const queryClient = useQueryClient();

    return useMutation<DocumentListItem, Error, MoveVariables, MoveSnapshot>({
        mutationFn: ({ id, folderId }) => moveDocument(id, folderId),
        onMutate: async ({ id, folderId }) => {
            const detailKey = ['documents', id];
            await Promise.all([
                queryClient.cancelQueries({ queryKey: documentsKey, exact: true }),
                queryClient.cancelQueries({ queryKey: detailKey, exact: true }),
            ]);

            const snapshot: MoveSnapshot = {
                list: queryClient.getQueryData<DocumentListItem[]>(documentsKey),
                detail: queryClient.getQueryData<DocumentDetail>(detailKey),
            };

            if (snapshot.list) {
                queryClient.setQueryData<DocumentListItem[]>(documentsKey, snapshot.list.map(
                    (doc) => (doc.id === id ? { ...doc, folderId } : doc)));
            }
            if (snapshot.detail) {
                queryClient.setQueryData<DocumentDetail>(detailKey, { ...snapshot.detail, folderId });
            }

            return snapshot;
        },
        onError: (_error, { id }, snapshot) => {
            if (snapshot?.list) queryClient.setQueryData(documentsKey, snapshot.list);
            if (snapshot?.detail) queryClient.setQueryData(['documents', id], snapshot.detail);
        },
        onSettled: (_data, _error, { id }) => {
            queryClient.invalidateQueries({ queryKey: documentsKey, exact: true });
            queryClient.invalidateQueries({ queryKey: ['documents', id], exact: true });
        },
    });
}

export function useDeleteDocument() {
    const queryClient = useQueryClient();

    return useMutation({
        mutationFn: (id: number) => deleteDocument(id),
        onSuccess: () => queryClient.invalidateQueries({ queryKey: documentsKey }),
    });
}

/** Queues a document for processing again (e.g. after OCR was installed). */
export function useReprocessDocument(id: number) {
    const queryClient = useQueryClient();

    return useMutation({
        mutationFn: () => reprocessDocument(id),
        onSuccess: (doc) => {
            // Status is now Uploaded, so useDocument starts polling until processing finishes.
            queryClient.setQueryData(['documents', id], doc);
            queryClient.invalidateQueries({ queryKey: documentsKey, exact: true });
        },
    });
}

export function useChatHistory(id: number) {
    return useQuery({
        queryKey: ['documents', id, 'chat'],
        queryFn: () => getChatHistory(id),
        enabled: Number.isInteger(id) && id > 0,
        retry: false,
    });
}

export function useAskDocument(id: number) {
    const queryClient = useQueryClient();

    return useMutation({
        mutationFn: (question: string) => askDocument(id, question),
        onSuccess: () => queryClient.invalidateQueries({ queryKey: ['documents', id, 'chat'] }),
    });
}

export function useSummarizeDocument(id: number) {
    const queryClient = useQueryClient();

    return useMutation({
        mutationFn: () => summarizeDocument(id),
        onSuccess: (doc) => {
            queryClient.setQueryData(['documents', id], doc);
            queryClient.invalidateQueries({ queryKey: documentsKey });
        },
    });
}
