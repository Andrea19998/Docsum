import type { DragEvent } from 'react';

/** Custom type so only our own document drags are accepted as moves (not text or links). */
const DOCUMENT_TYPE = 'application/x-docsum-document';

export function startDocumentDrag(e: DragEvent, document: { id: number; fileName: string }) {
    e.dataTransfer.setData(DOCUMENT_TYPE, String(document.id));
    e.dataTransfer.setData('text/plain', document.fileName);
    e.dataTransfer.effectAllowed = 'move';
}

// During dragover only the types are readable, not the data itself.
export const isDocumentDrag = (e: DragEvent | globalThis.DragEvent) =>
    e.dataTransfer?.types.includes(DOCUMENT_TYPE) ?? false;

export const isFileDrag = (e: DragEvent | globalThis.DragEvent) =>
    e.dataTransfer?.types.includes('Files') ?? false;

export function draggedDocumentId(e: DragEvent): number | null {
    const id = Number(e.dataTransfer.getData(DOCUMENT_TYPE));
    return Number.isInteger(id) && id > 0 ? id : null;
}
