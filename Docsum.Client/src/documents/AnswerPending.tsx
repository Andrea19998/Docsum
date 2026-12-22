import { useEffect, useState } from 'react';

const SLOW_AFTER_MS = 12_000;

export default function AnswerPending({ readingFiles }: { readingFiles: boolean }) {
    const [slow, setSlow] = useState(false);

    useEffect(() => {
        const timer = setTimeout(() => setSlow(true), SLOW_AFTER_MS);
        return () => clearTimeout(timer);
    }, []);

    if (slow) return 'Still working. When the AI is busy, this can take a minute or two...';
    return readingFiles ? 'Reading your files, then answering...' : 'Thinking...';
}
