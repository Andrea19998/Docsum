import { useEffect, useState } from 'react';
import { Link, Outlet, useNavigate } from 'react-router-dom';
import { Files, Folder as FolderIcon, Menu } from 'lucide-react';
import { useAuth, useLogout } from '../auth/useAuth.ts';
import { useDocuments } from '../documents/useDocuments.ts';
import { useFolders } from '../folders/useFolders.ts';
import { isFileDrag } from '../library/dnd.ts';
import { LibraryActionsContext, useLibraryActionsState } from '../library/libraryActions.ts';
import Toast from '../library/Toast.tsx';
import { useDropTarget } from '../library/useDropTarget.ts';
import FolderTree from './FolderTree.tsx';
import UploadButton from './UploadButton.tsx';
import styles from './LibraryLayout.module.css';

export type LibraryContext = {
    selectedFolderId: number | null;
    setSelectedFolderId: (id: number | null) => void;
};

// A PDF dropped next to a target would otherwise make the browser open it and leave the app.
function usePreventStrayFileDrops() {
    useEffect(() => {
        const block = (e: DragEvent) => {
            if (!isFileDrag(e)) return;
            e.preventDefault();
            if (e.dataTransfer) e.dataTransfer.dropEffect = 'none';
        };
        window.addEventListener('dragover', block);
        window.addEventListener('drop', block);
        return () => {
            window.removeEventListener('dragover', block);
            window.removeEventListener('drop', block);
        };
    }, []);
}

function LibraryLayout() {
    const { user } = useAuth();
    const logout = useLogout();
    const navigate = useNavigate();

    const [selectedFolderId, setSelectedFolderId] = useState<number | null>(null);
    const [sidebarOpen, setSidebarOpen] = useState(false);

    const foldersQuery = useFolders();
    const documentsQuery = useDocuments();
    const folders = foldersQuery.data ?? [];
    const documents = documentsQuery.data ?? [];

    const { actions, toast, dismissToast } = useLibraryActionsState(folders);
    usePreventStrayFileDrops();

    // A folder may disappear after a delete (or in another tab); derive the safe value in render.
    const activeFolderId = selectedFolderId !== null
        && folders.some((f) => f.id === selectedFolderId)
        ? selectedFolderId
        : null;
    const selectedFolder = folders.find((f) => f.id === activeFolderId) ?? null;

    const selectFolder = (id: number | null) => {
        setSelectedFolderId(id);
        setSidebarOpen(false);
        navigate('/');
    };

    return (
        <LibraryActionsContext.Provider value={actions}>
            <div className={styles.shell}>
                <header className={styles.header}>
                    <button
                        type="button"
                        className={styles.menuToggle}
                        onClick={() => setSidebarOpen((open) => !open)}
                        aria-label="Toggle folders"
                        aria-expanded={sidebarOpen}
                    >
                        <Menu size={20} aria-hidden="true" />
                    </button>
                    <Link to="/" className={styles.brand}>Docsum</Link>
                    <div className={styles.account}>
                        <span className={styles.email}>{user?.email}</span>
                        <button className={styles.logout} onClick={() => logout.mutate()}>
                            Log out
                        </button>
                    </div>
                </header>

                <div className={styles.body}>
                    <aside className={`${styles.sidebar} ${sidebarOpen ? styles.open : ''}`}>
                        <UploadBox folderId={activeFolderId} folderName={selectedFolder?.name ?? null} />

                        <nav className={styles.nav} aria-label="Document library">
                            <AllDocumentsRow
                                selected={activeFolderId === null}
                                count={documents.length}
                                onSelect={() => selectFolder(null)}
                            />

                            {foldersQuery.isPending && <p className={styles.hint}>Loading folders...</p>}
                            {foldersQuery.isError && (
                                <p className={styles.error}>
                                    {foldersQuery.error instanceof Error
                                        ? foldersQuery.error.message
                                        : 'Could not load folders.'}
                                </p>
                            )}

                            <FolderTree
                                folders={folders}
                                documents={documents}
                                selectedFolderId={activeFolderId}
                                onSelectFolder={selectFolder}
                            />
                        </nav>

                        <p className={styles.dndHint}>
                            Drag documents onto a folder to move them, or drop PDFs from your computer to upload.
                        </p>
                    </aside>

                    {sidebarOpen && (
                        <button
                            type="button"
                            className={styles.overlay}
                            aria-label="Close folders"
                            onClick={() => setSidebarOpen(false)}
                        />
                    )}

                    <section className={styles.content}>
                        <Outlet context={{ selectedFolderId: activeFolderId, setSelectedFolderId } satisfies LibraryContext} />
                    </section>
                </div>

                <Toast toast={toast} onDismiss={dismissToast} />
            </div>
        </LibraryActionsContext.Provider>
    );
}

function UploadBox({ folderId, folderName }: { folderId: number | null; folderName: string | null }) {
    const { isOver, dropProps } = useDropTarget({ folderId, accept: { files: true } });

    return (
        <div className={`${styles.uploadBox} ${isOver ? styles.dropOver : ''}`} {...dropProps}>
            <span className={styles.uploadLabel}>Upload to</span>
            <span className={styles.uploadFolder} title={folderName ?? 'All documents'}>
                {folderName
                    ? <FolderIcon size={18} className={styles.uploadFolderIcon} aria-hidden="true" />
                    : <Files size={18} className={styles.uploadFolderIcon} aria-hidden="true" />}
                <span className={styles.uploadFolderName}>{folderName ?? 'All documents'}</span>
            </span>
            <UploadButton folderId={folderId} />
            <span className={styles.uploadHint}>
                {isOver ? 'Drop to upload here' : 'or drop PDFs here'}
            </span>
        </div>
    );
}

function AllDocumentsRow({ selected, count, onSelect }: { selected: boolean; count: number; onSelect: () => void }) {
    const { isOver, dropProps } = useDropTarget({ folderId: null });

    return (
        <button
            type="button"
            className={`${styles.allRow} ${selected ? styles.selected : ''} ${isOver ? styles.dropOver : ''}`}
            onClick={onSelect}
            {...dropProps}
        >
            <Files className={styles.allIcon} size={16} aria-hidden="true" />
            <span className={styles.allLabel}>All documents</span>
            <span className={styles.count}>{count}</span>
        </button>
    );
}

export default LibraryLayout;
