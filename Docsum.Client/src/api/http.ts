export class ApiError extends Error {
    readonly status: number;

    constructor(status: number, message: string) {
        super(message);
        this.name = 'ApiError';
        this.status = status;
    }
}

export async function api<T>(path: string, init?: RequestInit): Promise<T> {
    const res = await fetch(path, init);

    if (!res.ok) {
        const body = await res.json().catch(() => null);
        const message =
            typeof body?.error === 'string' ? body.error
            : typeof body?.title === 'string' ? body.title
            : `Request failed (${res.status})`;
        throw new ApiError(res.status, message);
    }

    if (res.status === 204) return undefined as T;
    return res.json() as Promise<T>;
}
