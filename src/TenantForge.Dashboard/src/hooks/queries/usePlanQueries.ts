import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { toast } from "sonner";
import { apiFetch, unwrap } from "@/api/client";
import type { components } from "@/api/schema";
import { useActorContext } from "@/hooks/useActorContext";
import { useApiClient } from "./useSystemQueries";

export type PlanSummaryDto = components["schemas"]["PlanSummaryDto"];
export type PlanLintResponse = components["schemas"]["PlanLintResponse"];
export type PlanManifestDto = components["schemas"]["PlanManifestDto"];

export interface PlanDetailDto extends PlanSummaryDto {
  manifest: PlanManifestDto;
  lintReport?: PlanLintResponse | null;
}

export function usePlans() {
  const api = useApiClient();
  return useQuery({
    queryKey: ["plans"],
    queryFn: async () =>
      (unwrap(await api.GET("/api/v1/plans")) as unknown as { items: components["schemas"]["PlanSummaryDto"][] }).items,
  });
}

export function usePlanDetail(planId: string | undefined) {
  const { identity } = useActorContext();
  return useQuery({
    queryKey: ["plan", planId],
    enabled: Boolean(planId),
    queryFn: async () => apiFetch<PlanDetailDto>(identity, `/api/v1/plans/${planId}`),
  });
}

export function useLintPlan() {
  const api = useApiClient();
  return useMutation({
    mutationFn: async (manifest: PlanManifestDto) =>
      unwrap(await api.POST("/api/v1/plans/lint", { body: { manifest } })),
    onError: (err) => toast.error(err.message),
  });
}

export function usePublishPlan() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async (body: {
      version: string;
      sequence: number;
      manifest: PlanManifestDto;
      requiresApproval: boolean;
    }) => unwrap(await api.POST("/api/v1/plans", { body })),
    onSuccess: (data) => {
      void qc.invalidateQueries({ queryKey: ["plans"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success(`Published plan ${data.version} (seq ${data.sequence})`);
    },
    onError: (err) => toast.error(err.message),
  });
}

export function useApprovePlan() {
  const api = useApiClient();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: async ({ planId }: { planId: string; note?: string }) =>
      unwrap(
        await api.POST("/api/v1/plans/{planId}/approve", {
          params: { path: { planId } },
        })
      ),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ["plans"] });
      void qc.invalidateQueries({ queryKey: ["audit-events"] });
      toast.success("Plan approved");
    },
    onError: (err) => toast.error(err.message),
  });
}
