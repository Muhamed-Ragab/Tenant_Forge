import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { formatETag, unwrap } from "@/api/client";
import type { components } from "@/api/schema";
import { useApiClient } from "./useSystemQueries";

export type RunStatusDto = components["schemas"]["RunStatusDto"];
export type RunTargetDto = components["schemas"]["RunTargetDto"];

export function useRuns() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["runs"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/runs")) as unknown as { items: components["schemas"]["RunStatusDto"][] }).items,
    refetchInterval: 5_000,
  });
}

export function useRun(runId: string | undefined) {
  const api = useApiClient();
  return useQuery({
    queryKey: ["run", runId],
    enabled: Boolean(runId),
    queryFn: async () => {
      const res = await api.GET("/api/v1/runs/{runId}", {
        params: { path: { runId: runId! } },
      });
      return { run: unwrap(res), etag: res.response.headers.get("ETag") };
    },
    refetchInterval: 5_000,
  });
}

export function useRunTargets(runId: string | undefined) {
  const api = useApiClient();
  return useQuery({
    queryKey: ["run-targets", runId],
    enabled: Boolean(runId),
    queryFn: async () =>
      (unwrap(
        await api.GET("/api/v1/runs/{runId}/targets", {
          params: { path: { runId: runId! } },
        })
      ) as unknown as { items: components["schemas"]["RunTargetDto"][] }).items,
    refetchInterval: 5_000,
  });
}

export function useCreateRun() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (body: {
      planId: string;
      maxParallelism: number;
      includeNewTenants: boolean;
    }) => unwrap(await api.POST("/api/v1/runs", { body })),
    onSuccess: (data) => {
      void qc.invalidateQueries({ queryKey: ["runs"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Created migration run ${data.runId.slice(0, 8)}`);
    },
    onError: (err) => toast.error(err.message),
  });
}

type RunAction = "canary-approve" | "pause" | "resume" | "abort" | "accept-exceptions";

export function useRunAction(runId: string) {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async ({
      action,
      rowVersion,
      reason,
    }: {
      action: RunAction;
      rowVersion: number;
      reason?: string;
    }) => {
      const headers = { "If-Match": formatETag(rowVersion) };
      if (action === "canary-approve") {
        return unwrap(
          await api.POST("/api/v1/runs/{runId}/canary-approve", {
            params: { path: { runId } },
            headers,
          })
        );
      }
      if (action === "resume") {
        return unwrap(
          await api.POST("/api/v1/runs/{runId}/resume", {
            params: { path: { runId } },
            headers,
          })
        );
      }
      if (action === "pause") {
        return unwrap(
          await api.POST("/api/v1/runs/{runId}/pause", {
            params: { path: { runId } },
            headers,
            body: { reason: reason ?? "Operator paused" },
          })
        );
      }
      if (action === "abort") {
        return unwrap(
          await api.POST("/api/v1/runs/{runId}/abort", {
            params: { path: { runId } },
            headers,
            body: { reason: reason ?? "Operator aborted" },
          })
        );
      }
      return unwrap(
        await api.POST("/api/v1/runs/{runId}/accept-exceptions", {
          params: { path: { runId } },
          headers,
          body: { reason: reason ?? "Exceptions accepted" },
        })
      );
    },
    onSuccess: (_data, vars) => {
      void qc.invalidateQueries({ queryKey: ["run", runId] });
      void qc.invalidateQueries({ queryKey: ["runs"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Run action '${vars.action}' succeeded`);
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useTargetAction(runId: string) {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async ({
      targetId,
      action,
      reason,
    }: {
      targetId: string;
      action: "retry" | "quarantine";
      reason?: string;
    }) => {
      if (action === "retry") {
        return unwrap(
          await api.POST("/api/v1/targets/{targetId}/retry", {
            params: { path: { targetId } },
          })
        );
      }
      return unwrap(
        await api.POST("/api/v1/targets/{targetId}/quarantine", {
          params: { path: { targetId } },
          body: { reason: reason ?? "Quarantined by operator" },
        })
      );
    },
    onSuccess: (_data, vars) => {
      void qc.invalidateQueries({ queryKey: ["run-targets", runId] });
      void qc.invalidateQueries({ queryKey: ["run", runId] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Target ${vars.action} succeeded`);
    },
    onError: (err) => toast.error(err.message),
  });
}
