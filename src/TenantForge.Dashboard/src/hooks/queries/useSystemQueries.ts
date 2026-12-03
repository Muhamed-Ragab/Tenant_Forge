import { useMemo } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { apiFetch, createApiClient, createKyClient, unwrap } from "@/api/client";
import type { components } from "@/api/schema";
import { useActorContext } from "@/hooks/useActorContext";

export type KillSwitchDto = components["schemas"]["KillSwitchDto"];
export type TenantSummaryDto = components["schemas"]["TenantSummaryDto"];
export type AuditEventDto = components["schemas"]["AuditEventDto"];

export interface CheckTenantConnectionResponse {
  reachable: boolean;
  latencyMs: number | null;
  serverVersion: string | null;
  schemaExists: boolean | null;
  sanitizedError: string | null;
}

export function useApiClient() {
  const { identity } = useActorContext();
  return useMemo(() => createApiClient(() => identity), [identity]);
}

export function useHealth() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["health"],
    queryFn: async () => unwrap(await api.GET("/health")),
    refetchInterval: 15_000,
  });
}

export function useKillSwitch() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["kill-switch"],
    queryFn: async () => unwrap(await api.GET("/api/v1/system/kill-switch")),
    refetchInterval: 10_000,
  });
}

export function useSetKillSwitch() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (body: { active: boolean; reason: string }) =>
      unwrap(await api.POST("/api/v1/system/kill-switch", { body })),
    onSuccess: (data) => {
      void qc.invalidateQueries({ queryKey: ["kill-switch"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(data.active ? "Global kill switch activated" : "Global kill switch deactivated");
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useTenants() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["tenants"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/tenants")) as unknown as { items: TenantSummaryDto[] }).items,
  });
}

export function useRegisterTenant() {
  const { identity } = useActorContext();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (body: {
      slug: string;
      tier: "Standard" | "Enterprise" | "Internal";
      isolationMode: "SchemaPerTenant" | "DatabasePerTenant";
      hostKey: string;
      connectionRef: string;
      schemaName?: string | null;
    }) =>
      apiFetch<TenantSummaryDto>(identity, "/api/v1/tenants", {
        method: "POST",
        body: JSON.stringify(body),
      }),
    onSuccess: (tenant) => {
      void qc.invalidateQueries({ queryKey: ["tenants"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Registered tenant ${tenant.slug}`);
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useCheckTenantConnection() {
  const { identity } = useActorContext();
  return useMutation({
    mutationFn: async (body: {
      connectionRef: string;
      isolationMode: "SchemaPerTenant" | "DatabasePerTenant";
      schemaName?: string | null;
    }) =>
      apiFetch<CheckTenantConnectionResponse>(identity, "/api/v1/tenants/check-connection", {
        method: "POST",
        body: JSON.stringify(body),
      }),
    onError: (err) => toast.error(err.message),
  });
}

export function useDeleteTenant() {
  const { identity } = useActorContext();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (tenantId: string) => {
      const client = createKyClient(() => identity);
      const path = `api/v1/tenants/${tenantId}`;
      await client.delete(import.meta.env.VITE_API_BASE_URL ? path : `/${path}`);
    },
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ["tenants"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success("Tenant removed");
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useAuditEvents() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["audit-events"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/audit-events")) as unknown as { items: components["schemas"]["AuditEventDto"][] }).items,
  });
}
