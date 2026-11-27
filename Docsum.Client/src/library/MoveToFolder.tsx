import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from 'react';
import { createPortal } from 'react-dom';
import { Check, ChevronDown, Ellipsis, Files, Folder as FolderIcon, FolderInput } from 'lucide-react';
import { useFolders } from '../folders/useFolders.ts';
import { flattenFolders } from '../folders/utils.ts';
import { useLibraryActions } from './libraryActions.ts';
import styles from './MoveToFolder.module.css';

type Props = {
    document: { id: number; fileName: string; folderId: number | null };
    /** "icon": a ⋯ button for list rows. "chip": shows the current folder, for the document page. */
    variant: 'icon' | 'chip';
    className?: string;
};

type Position = { top: number; left: number; maxHeight: number };

const MENU_WIDTH = 240;
const GAP = 4;

export default function MoveToFolder({ document, variant, className }: Props) {
    const { moveDocument, folderName } = useLibraryActions();
    const folders = useFolders().data ?? [];
    const [open, setOpen] = useState(false);
    const [position, setPosition] = useState<Position | null>(null);
    const trigger = useRef<HTMLButtonElement>(null);
    const menu = useRef<HTMLDivElement>(null);
    const menuId = useId();

    const options = [
        { id: null, name: 'All documents', depth: 0 },
        ...flattenFolders(folders).map((f) => ({ id: f.id as number | null, name: f.name, depth: f.depth + 1 })),
    ];

    const close = (restoreFocus = true) => {
        setOpen(false);
        if (restoreFocus) trigger.current?.focus();
    };

    // Fixed positioning in a portal: escapes the sidebar's scroll clipping and its mobile transform.
    useLayoutEffect(() => {
        if (!open || !trigger.current) return;
        const rect = trigger.current.getBoundingClientRect();
        const spaceBelow = window.innerHeight - rect.bottom - GAP - 8;
        const spaceAbove = rect.top - GAP - 8;
        const below = spaceBelow >= 220 || spaceBelow >= spaceAbove;
        const maxHeight = Math.min(360, below ? spaceBelow : spaceAbove);
        const left = Math.min(
            Math.max(8, variant === 'chip' ? rect.left : rect.right - MENU_WIDTH),
            window.innerWidth - MENU_WIDTH - 8,
        );
        setPosition({
            top: below ? rect.bottom + GAP : rect.top - GAP - maxHeight,
            left,
            maxHeight,
        });
    }, [open, variant]);

    // The menu only exists once its position is known, so focus it from here.
    useEffect(() => {
        if (open && position) {
            menu.current?.querySelector<HTMLButtonElement>('button:not(:disabled)')?.focus();
        }
    }, [open, position]);

    useEffect(() => {
        if (!open) return;

        const onPointerDown = (e: PointerEvent) => {
            const target = e.target as Node;
            if (!menu.current?.contains(target) && !trigger.current?.contains(target)) close(false);
        };
        const onViewportChange = (e: Event) => {
            // Scrolling a long folder list inside the menu must not close it.
            if (e.target instanceof Node && menu.current?.contains(e.target)) return;
            close(false);
        };

        window.addEventListener('pointerdown', onPointerDown);
        window.addEventListener('resize', onViewportChange);
        window.addEventListener('scroll', onViewportChange, true);
        return () => {
            window.removeEventListener('pointerdown', onPointerDown);
            window.removeEventListener('resize', onViewportChange);
            window.removeEventListener('scroll', onViewportChange, true);
        };
    }, [open]);

    const onMenuKeyDown = (e: KeyboardEvent) => {
        const items = [...(menu.current?.querySelectorAll<HTMLButtonElement>('button:not(:disabled)') ?? [])];
        const index = items.indexOf(window.document.activeElement as HTMLButtonElement);

        if (e.key === 'Escape') {
            e.preventDefault();
            close();
        } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
            e.preventDefault();
            const step = e.key === 'ArrowDown' ? 1 : -1;
            items[(index + step + items.length) % items.length]?.focus();
        } else if (e.key === 'Home' || e.key === 'End') {
            e.preventDefault();
            items[e.key === 'Home' ? 0 : items.length - 1]?.focus();
        } else if (e.key === 'Tab') {
            close(false);
        }
    };

    const choose = (folderId: number | null) => {
        moveDocument(document.id, folderId);
        close();
    };

    const currentName = folderName(document.folderId);

    return (
        <>
            {variant === 'icon' ? (
                <button
                    ref={trigger}
                    type="button"
                    className={`${styles.iconTrigger} ${open ? styles.active : ''} ${className ?? ''}`}
                    onClick={() => setOpen((o) => !o)}
                    aria-haspopup="menu"
                    aria-expanded={open}
                    aria-controls={open ? menuId : undefined}
                    aria-label={`Move "${document.fileName}"`}
                    title="Move to folder"
                >
                    <Ellipsis size={16} aria-hidden="true" />
                </button>
            ) : (
                <button
                    ref={trigger}
                    type="button"
                    className={`${styles.chip} ${open ? styles.active : ''} ${className ?? ''}`}
                    onClick={() => setOpen((o) => !o)}
                    aria-haspopup="menu"
                    aria-expanded={open}
                    aria-controls={open ? menuId : undefined}
                    aria-label={`Folder: ${currentName}. Move to another folder`}
                    title="Move to folder"
                >
                    {document.folderId === null
                        ? <Files size={14} aria-hidden="true" />
                        : <FolderIcon size={14} aria-hidden="true" />}
                    <span className={styles.chipLabel}>{currentName}</span>
                    <ChevronDown size={14} aria-hidden="true" />
                </button>
            )}

            {open && position && createPortal(
                <div
                    ref={menu}
                    id={menuId}
                    role="menu"
                    aria-label={`Move "${document.fileName}" to`}
                    className={styles.menu}
                    style={{ top: position.top, left: position.left, width: MENU_WIDTH, maxHeight: position.maxHeight }}
                    onKeyDown={onMenuKeyDown}
                >
                    <div className={styles.menuTitle}>
                        <FolderInput size={14} aria-hidden="true" />
                        Move to
                    </div>
                    {options.map((option) => {
                        const isCurrent = option.id === document.folderId;
                        return (
                            <button
                                key={option.id ?? 'root'}
                                type="button"
                                role="menuitem"
                                className={`${styles.option} ${isCurrent ? styles.current : ''}`}
                                style={{ paddingLeft: 10 + option.depth * 14 }}
                                disabled={isCurrent}
                                onClick={() => choose(option.id)}
                            >
                                {option.id === null
                                    ? <Files size={15} className={styles.optionIcon} aria-hidden="true" />
                                    : <FolderIcon size={15} className={styles.optionIcon} aria-hidden="true" />}
                                <span className={styles.optionName}>{option.name}</span>
                                {isCurrent && <Check size={15} className={styles.check} aria-label="Current folder" />}
                            </button>
                        );
                    })}
                    {folders.length === 0 && (
                        <p className={styles.empty}>Create a folder in the sidebar to organise letters.</p>
                    )}
                </div>,
                window.document.body,
            )}
        </>
    );
}
