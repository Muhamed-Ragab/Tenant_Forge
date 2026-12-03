import { useEffect, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";

export interface RunStreamEvent {
  runId: string;
  status: string;
  rowVersion: number;
  pauseReason: string | null;
}

export function useRunStream(runId: string | undefined, enabled: boolean) {
  const queryClient = useQueryClient();
  const [connected, setConnected] = useState(false);
  const [lastEvent, setLastEvent] = useState<RunStreamEvent | null>(null);
  const [streamError, setStreamError] = useState<string | null>(null);

  useEffect(() => {
    if (!runId || !enabled) {
      setConnected(false);
      return;
    }

    const baseUrl = import.meta.env.VITE_API_BASE_URL ?? "";
    const es = new EventSource(`${baseUrl}/api/v1/runs/${runId}/events`);

    es.onopen = () => {
      setConnected(true);
      setStreamError(null);
    };

    es.addEventListener("run-status", (event) => {
      try {
        const parsed = JSON.parse((event as MessageEvent<string>).data) as RunStreamEvent;
        setLastEvent(parsed);
        void queryClient.invalidateQueries({ queryKey: ["run", runId] });
        void queryClient.invalidateQueries({ queryKey: ["run-targets", runId] });
        void queryClient.invalidateQueries({ queryKey: ["runs"] });
      } catch {
        // Ignore malformed frame
      }
    });

    es.addEventListener("error", () => {
      setConnected(false);
      setStreamError("SSE stream disconnected; falling back to polling.");
    });

    return () => {
      es.close();
      setConnected(false);
    };
  }, [runId, enabled, queryClient]);

  return { connected, lastEvent, streamError };
}
