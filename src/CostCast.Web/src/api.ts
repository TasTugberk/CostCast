/** Error from the API with the Turkish message from the server (ProblemDetails.detail). */
export class ApiError extends Error {
  constructor(public status: number, message: string) {
    super(message);
  }
}

export async function api<T>(path: string, init: RequestInit = {}): Promise<T> {
  const res = await fetch(path, {
    credentials: 'same-origin',
    ...init,
    headers: { Accept: 'application/json', ...(init.body ? { 'Content-Type': 'application/json' } : {}), ...init.headers }
  });
  if (!res.ok) {
    let detail = '';
    try {
      const body = await res.json();
      detail = body?.detail ?? '';
    } catch {
      /* no JSON body */
    }
    throw new ApiError(res.status, detail || defaultMessage(res.status));
  }
  return res.status === 204 ? (undefined as T) : ((await res.json()) as T);
}

function defaultMessage(status: number) {
  if (status === 401) return 'Oturumunuz kapanmış. Yeniden giriş yapın.';
  if (status === 403) return 'Bu işlem için yetkiniz yok.';
  if (status >= 500) return 'Sunucuda bir hata oluştu. Biraz sonra tekrar deneyin.';
  return 'İstek tamamlanamadı.';
}
