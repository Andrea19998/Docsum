import { useEffect, useRef, useState, type DragEvent } from 'react';
import { draggedDocumentId, isDocumentDrag, isFileDrag } from './dnd.ts';
import { useLibraryActions } from './libraryActions.ts';

type Options = {
    folderId: number | null;
    accept?: { documents?: boolean; files?: boolean };
    onLinger?: () => void;
};

const LINGER_MS = 700;
export function useDropTarget({ folderId, accept = { documents: true, files: true }, onLinger }: Options) {
    const { moveDocument, uploadFiles } = useLibraryActions();
    const [isOver, setIsOver] = useState(false);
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
