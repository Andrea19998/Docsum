import { useRef } from 'react';
import { Upload } from 'lucide-react';
import { useLibraryActions } from '../library/libraryActions.ts';
import styles from './UploadButton.module.css';

/** Opens the file picker; validation and feedback live in the shared library actions. */
export default function UploadButton({ folderId }: { folderId: number | null }) {
    const { uploadFiles, isUploading } = useLibraryActions();
    const input = useRef<HTMLInputElement>(null);

    return (
        <>
            <button
                type="button"
                className={styles.button}
                onClick={() => input.current?.click()}
                disabled={isUploading}
            >
                <Upload size={16} aria-hidden="true" />
                {isUploading ? 'Uploading...' : 'Upload PDF'}
            </button>
            <input
                ref={input}
                type="file"
                accept="application/pdf,.pdf"
                multiple
                hidden
                onChange={(e) => {
                    const files = [...(e.target.files ?? [])];
                    e.target.value = '';
                    if (files.length) uploadFiles(files, folderId);
                }}
            />
        </>
    );
}
