import { Badge } from "@/components/ui/badge";
import { cn } from "@/lib/utils";

type StatusTone = "default" | "secondary" | "success" | "warning" | "accent" | "destructive" | "outline";

const TONE_CLASSES: Record<StatusTone, { variant: "default" | "secondary" | "destructive" | "outline"; className?: string }> = {
  default: { variant: "default" },
  secondary: { variant: "secondary" },
  outline: { variant: "outline" },
  destructive: { variant: "destructive" },
  success: {
    variant: "outline",
    className:
      "border-emerald-200 bg-emerald-50 text-emerald-800 dark:border-emerald-800/60 dark:bg-emerald-950/60 dark:text-emerald-300",
  },
  warning: {
    variant: "outline",
    className:
      "border-amber-200 bg-amber-50 text-amber-800 dark:border-amber-800/60 dark:bg-amber-950/60 dark:text-amber-300",
  },
  accent: {
    variant: "outline",
    className:
      "border-orange-200 bg-orange-50 text-[#C2410C] dark:border-orange-800/60 dark:bg-orange-950/60 dark:text-orange-300",
  },
};

const STATUS_TONES: Record<string, StatusTone> = {
  Succeeded: "success",
  Completed: "success",
  Active: "success",
  Low: "success",
  Waived: "secondary",
  Resolved: "success",
  Running: "default",
  Migrating: "default",
  CanaryRunning: "default",
  PreflightChecking: "default",
  Verifying: "default",
  Pending: "outline",
  Queued: "outline",
  Adopting: "default",
  CanaryWaitingApproval: "warning",
  CanarySoaking: "warning",
  Paused: "warning",
  PausedByOperator: "warning",
  PausedByBreaker: "accent",
  CompletedWithExceptions: "warning",
  Medium: "warning",
  High: "accent",
  BlockedByDrift: "accent",
  Quarantined: "accent",
  Open: "destructive",
  Failed: "destructive",
  Aborted: "destructive",
  Critical: "destructive",
  Decommissioned: "outline",
};

export function StatusBadge({ status }: { status: string }) {
  const tone = STATUS_TONES[status] ?? "secondary";
  const cfg = TONE_CLASSES[tone];
  return (
    <Badge variant={cfg.variant} className={cn(cfg.className)}>
      {status}
    </Badge>
  );
}
