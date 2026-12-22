const MAX_IMAGE_SIDE = 2000;
const MAX_PDF_BYTES = 10 * 1024 * 1024;

export const MAX_CHAT_FILES = 3;
export const CHAT_FILE_TYPES = 'image/jpeg,image/png,image/webp,application/pdf';

export async function prepareChatFile(file: File): Promise<File> {
    if (file.type === 'application/pdf') {
        if (file.size > MAX_PDF_BYTES) throw new Error(`"${file.name}" is larger than 10 MB.`);
        return file;
    }

    if (!file.type.startsWith('image/')) {
        throw new Error(`"${file.name}" is not supported. Attach a photo or a PDF.`);
    }

    const bitmap = await createImageBitmap(file, { imageOrientation: 'from-image' }).catch(() => {
        throw new Error(`"${file.name}" could not be opened. Try a JPG or PNG photo.`);
    });

    const scale = Math.min(1, MAX_IMAGE_SIDE / Math.max(bitmap.width, bitmap.height));
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(bitmap.width * scale));
    canvas.height = Math.max(1, Math.round(bitmap.height * scale));

    const context = canvas.getContext('2d');
    if (!context) throw new Error('This browser cannot process photos.');
    context.fillStyle = '#ffffff';
    context.fillRect(0, 0, canvas.width, canvas.height);
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
    bitmap.close();

    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.85));
    if (!blob) throw new Error(`"${file.name}" could not be processed.`);
    return new File([blob], `${file.name.replace(/\.[^.]+$/, '') || 'photo'}.jpg`, { type: 'image/jpeg' });
}
