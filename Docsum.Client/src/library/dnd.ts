import type { DragEvent } from 'react';

const DOCUMENT_TYPE = 'application/x-docsum-document';
export function startDocumentDrag(e: DragEvent, document: { id: number; fileName: string }) {
    e.dataTransfer.setData(DOCUMENT_TYPE, String(document.id));
    e.dataTransfer.setData('text/plain', document.fileName);
    e.dataTransfer.effectAllowed = 'move';
}
export const isDocumentDrag = (e: DragEvent) => e.dataTransfer.types.includes(DOCUMENT_TYPE);

export const isFileDrag = (e: DragEvent) => e.dataTransfer.types.includes('Files');

export function draggedDocumentId(e: DragEvent): number | null {
    const id = Number(e.dataTransfer.getData(DOCUMENT_TYPE));
    return Number.isInteger(id) && id > 0 ? id : null;
}
