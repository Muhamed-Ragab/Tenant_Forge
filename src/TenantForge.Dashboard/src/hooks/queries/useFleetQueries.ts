import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { apiFetch, createKyClient, unwrap } from "@/api/client";
import type { components } from "@/api/schema";
import { useActorContext } from "@/hooks/useActorContext";
import { useApiClient } from "./useSystemQueries";

export type HostDto = components["schemas"]["HostDto"];
export type DriftFindingDto = components["schemas"]["DriftFindingDto"];

export interface DriftScanResultDto {
  tenantsScanned: number;
  newFindingsCount: number;
  failedTenantsCount: number;
}

export function useDriftFindings() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["drift"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/drift")) as unknown as { items: DriftFindingDto[] }).items,
  });
}

export function useScanDrift() {
  const { identity } = useActorContext();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: () =>
      apiFetch<DriftScanResultDto>(identity, "/api/v1/drift/scan", { method: "POST" }),
    onSuccess: (res) => {
      void qc.invalidateQueries({ queryKey: ["drift"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(
        `Scanned ${res.tenantsScanned} tenant(s): ${res.newFindingsCount} new finding(s)` +
          (res.failedTenantsCount > 0 ? `, ${res.failedTenantsCount} failed` : "")
      );
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useWaiveDrift() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async ({
      findingId,
      reason,
      expiresAt,
      approvedBy,
    }: {
      findingId: string;
      reason: string;
      expiresAt: string;
      approvedBy?: string;
    }) =>
      unwrap(
        await api.POST("/api/v1/drift/{findingId}/waive", {
          params: { path: { findingId } },
          body: { reason, expiresAt, approvedBy: approvedBy || null },
        })
      ),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ["drift"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success("Drift finding waived");
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useHosts() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["hosts"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/hosts")) as unknown as { items: HostDto[] }).items,
  });
}

export function useRegisterHost() {
  const { identity } = useActorContext();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (body: {
      hostKey: string;
      maxConcurrentMigrations: number;
      connectionBudget: number;
      replicaLagThresholdMs?: number | null;
    }) =>
      apiFetch<HostDto>(identity, "/api/v1/hosts", {
        method: "POST",
        body: JSON.stringify(body),
      }),
    onSuccess: (host) => {
      void qc.invalidateQueries({ queryKey: ["hosts"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Registered host ${host.hostKey}`);
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useHostAction() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async ({
      hostKey,
      action,
      reason,
    }: {
      hostKey: string;
      action: "pause" | "resume";
      reason?: string;
    }) => {
      if (action === "pause") {
        return unwrap(
          await api.POST("/api/v1/hosts/{hostKey}/pause", {
            params: { path: { hostKey } },
            body: { reason: reason ?? "Paused by operator" },
          })
        );
      }
      return unwrap(
        await api.POST("/api/v1/hosts/{hostKey}/resume", {
          params: { path: { hostKey } },
        })
      );
    },
    onSuccess: (_data, vars) => {
      void qc.invalidateQueries({ queryKey: ["hosts"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Host ${vars.hostKey} ${vars.action === "pause" ? "paused" : "resumed"}`);
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useDeleteHost() {
  const { identity } = useActorContext();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (hostKey: string) => {
      const client = createKyClient(() => identity);
      const path = `api/v1/hosts/${encodeURIComponent(hostKey)}`;
      await client.delete(import.meta.env.VITE_API_BASE_URL ? path : `/${path}`);
    },
    onSuccess: (_data, hostKey) => {
      void qc.invalidateQueries({ queryKey: ["hosts"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Removed host ${hostKey}`);
    },
    onError: (err) => toast.error(err.message),
  });
}
