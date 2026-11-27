import ReactMarkdown, { type Components } from 'react-markdown';
import remarkGfm from 'remark-gfm';
import styles from './Markdown.module.css';

type Props = {
    children: string;
    className?: string;
};

// AI output is untrusted: react-markdown never renders raw HTML, and links open outside the app.
const components: Components = {
    a: ({ node: _node, ...props }) => <a {...props} target="_blank" rel="noopener noreferrer" />,
};

export default function Markdown({ children, className }: Props) {
    return (
        <div className={className ? `${styles.markdown} ${className}` : styles.markdown}>
            <ReactMarkdown remarkPlugins={[remarkGfm]} components={components}>
                {children}
            </ReactMarkdown>
        </div>
    );
}
