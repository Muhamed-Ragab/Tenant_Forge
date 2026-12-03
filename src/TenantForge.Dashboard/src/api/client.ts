import ky, { HTTPError } from "ky";
import createClient, { type Middleware } from "openapi-fetch";
import type { paths } from "./schema";
import type { ActorIdentity } from "@/hooks/useActorContext";

export interface ProblemDetailsError {
  title?: string;
  detail?: string;
  status?: number;
}

export class ApiError extends Error {
  readonly status: number;
  readonly detail?: string;

  constructor(status: number, message: string, detail?: string) {
    super(message);
    this.name = "ApiError";
    this.status = status;
    this.detail = detail;
  }
}

export function createApiClient(getIdentity: () => ActorIdentity) {
  const client = createClient<paths>({
    baseUrl: import.meta.env.VITE_API_BASE_URL ?? "",
  });

  const authAndTraceMiddleware: Middleware = {
    async onRequest({ request }) {
      const { actorId, actorRole } = getIdentity();
      request.headers.set("X-Actor-Id", actorId);
      request.headers.set("X-Actor-Role", actorRole);
      request.headers.set("X-Correlation-Id", crypto.randomUUID());

      if (request.method === "POST" && !request.headers.has("Idempotency-Key")) {
        request.headers.set("Idempotency-Key", crypto.randomUUID());
      }
      return request;
    },
  };

  client.use(authAndTraceMiddleware);
  return client;
}

export function extractApiError(error: unknown, status = 500): ApiError {
  if (error && typeof error === "object") {
    const pd = error as ProblemDetailsError;
    const msg = pd.detail || pd.title || `Request failed with status ${pd.status ?? status}`;
    return new ApiError(pd.status ?? status, msg, pd.detail);
  }
  return new ApiError(status, String(error ?? "Unknown API error"));
}

export function formatETag(rowVersion: number): string {
  return `"${rowVersion}"`;
}

export function unwrap<T>(res: { data?: T; error?: unknown; response: Response }): T {
  if (res.error !== undefined || res.data === undefined) {
    throw extractApiError(res.error, res.response.status);
  }
  return res.data;
}

export function createKyClient(getIdentity: () => ActorIdentity) {
  const baseUrl = import.meta.env.VITE_API_BASE_URL ?? "";
  return ky.create({
    ...(baseUrl ? { prefix: baseUrl } : {}),
    retry: 0,
    hooks: {
      beforeRequest: [
        ({ request }) => {
          const { actorId, actorRole } = getIdentity();
          request.headers.set("X-Actor-Id", actorId);
          request.headers.set("X-Actor-Role", actorRole);
          request.headers.set("X-Correlation-Id", crypto.randomUUID());
          if (request.method === "POST" && !request.headers.has("Idempotency-Key")) {
            request.headers.set("Idempotency-Key", crypto.randomUUID());
          }
        },
      ],
    },
  });
}

export async function apiFetch<T>(
  identity: ActorIdentity,
  path: string,
  init?: RequestInit
): Promise<T> {
  const client = createKyClient(() => identity);
  const targetPath = import.meta.env.VITE_API_BASE_URL && path.startsWith("/") ? path.slice(1) : path;
  try {
    return await client(targetPath, {
      method: init?.method,
      body: init?.body,
      headers: init?.method === "POST" ? { "Content-Type": "application/json" } : undefined,
    }).json<T>();
  } catch (err) {
    if (err instanceof HTTPError) {
      const text = await err.response.text();
      let errBody: unknown = text;
      if (text) {
        try {
          errBody = JSON.parse(text);
        } catch {
          errBody = text;
        }
      }
      throw extractApiError(errBody, err.response.status);
    }
    throw err;
  }
}
