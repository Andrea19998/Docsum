import { useEffect, useRef, useState, type DragEvent } from 'react';
import { draggedDocumentId, isDocumentDrag, isFileDrag } from './dnd.ts';
import { useLibraryActions } from './libraryActions.ts';

type Options = {
    /** Target folder; null is the library root ("All documents"). */
    folderId: number | null;
    accept?: { documents?: boolean; files?: boolean };
    /** Called after hovering for a moment, e.g. to expand a collapsed folder. */
    onLinger?: () => void;
};

const LINGER_MS = 700;

/**
 * Makes an element accept dragged documents (move) and/or PDFs from the desktop (upload).
 * Spread `dropProps` on the element and use `isOver` for highlighting.
 */
export function useDropTarget({ folderId, accept = { documents: true, files: true }, onLinger }: Options) {
    const { moveDocument, uploadFiles } = useLibraryActions();
    const [isOver, setIsOver] = useState(false);
    // dragenter/dragleave also fire for child elements, so count them.
    const depth = useRef(0);
    const lingerTimer = useRef<number | undefined>(undefined);

    const accepts = (e: DragEvent) =>
        (accept.documents === true && isDocumentDrag(e)) || (accept.files === true && isFileDrag(e));

    const reset = () => {
        depth.current = 0;
        setIsOver(false);
        window.clearTimeout(lingerTimer.current);
    };

    useEffect(() => () => window.clearTimeout(lingerTimer.current), []);

    const dropProps = {
        onDragEnter: (e: DragEvent) => {
            if (!accepts(e)) return;
            e.preventDefault();
            depth.current += 1;
            if (depth.current === 1) {
                setIsOver(true);
                if (onLinger) lingerTimer.current = window.setTimeout(onLinger, LINGER_MS);
            }
        },
        onDragOver: (e: DragEvent) => {
            if (!accepts(e)) return;
            e.preventDefault(); // required to allow a drop
            e.stopPropagation();
            e.dataTransfer.dropEffect = isFileDrag(e) ? 'copy' : 'move';
        },
        onDragLeave: (e: DragEvent) => {
            if (!accepts(e)) return;
            depth.current = Math.max(0, depth.current - 1);
            if (depth.current === 0) reset();
        },
        onDrop: (e: DragEvent) => {
            if (!accepts(e)) return;
            e.preventDefault();
            e.stopPropagation();
            reset();

            if (isFileDrag(e)) {
                uploadFiles([...e.dataTransfer.files], folderId);
                return;
            }

            const id = draggedDocumentId(e);
            if (id !== null) moveDocument(id, folderId);
        },
    };

    return { isOver, dropProps };
}
