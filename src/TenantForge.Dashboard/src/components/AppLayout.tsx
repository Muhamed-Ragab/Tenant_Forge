import { useState, type ReactNode } from "react";
import { Link, useRouterState } from "@tanstack/react-router";
import {
  Activity,
  AlertTriangle,
  Database,
  FileCode2,
  History,
  LayoutDashboard,
  Menu,
  Monitor,
  Moon,
  Play,
  Server,
  ShieldAlert,
  Sun,
  X,
} from "lucide-react";
import { cn } from "@/lib/utils";
import { useActorContext, type ActorRole } from "@/hooks/useActorContext";
import { useTheme, type ThemeMode } from "@/hooks/useTheme";
import { useHealth, useKillSwitch } from "@/hooks/useControlPlaneQueries";
import { Badge } from "@/components/ui/badge";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";

const NAV_ITEMS = [
  { to: "/", label: "Overview", icon: LayoutDashboard },
  { to: "/runs", label: "Migration Runs", icon: Play },
  { to: "/plans", label: "Plans & Linter", icon: FileCode2 },
  { to: "/drift", label: "Schema Drift", icon: AlertTriangle },
  { to: "/hosts", label: "DB Hosts", icon: Server },
  { to: "/tenants", label: "Tenants", icon: Database },
  { to: "/audit", label: "Audit Trail", icon: History },
] as const;

const ROLES: ActorRole[] = ["Admin", "Operator", "Approver", "Publisher", "Viewer"];

export function AppLayout({ children }: { children: ReactNode }) {
  const [mobileOpen, setMobileOpen] = useState(false);
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  const { identity, setIdentity } = useActorContext();
  const { theme, setTheme } = useTheme();
  const { data: health, isError: healthError } = useHealth();
  const { data: killSwitch } = useKillSwitch();

  const cycleTheme = () => {
    const order: ThemeMode[] = ["light", "dark", "system"];
    const next = order[(order.indexOf(theme) + 1) % order.length];
    setTheme(next);
  };

  const isRouteActive = (to: string) =>
    to === "/" ? pathname === "/" : pathname === to || pathname.startsWith(`${to}/`);

  const sidebarContent = (
    <div className="flex h-full flex-col bg-card">
      <div className="flex h-14 items-center gap-2.5 border-b border-border px-4">
        <div className="flex h-8 w-8 items-center justify-center rounded-lg bg-primary text-primary-foreground">
          <Database className="h-4 w-4" aria-hidden="true" />
        </div>
        <div className="min-w-0">
          <div className="text-sm font-bold tracking-tight text-foreground">TenantForge</div>
          <div className="text-[11px] text-muted-foreground">Migration Control Plane</div>
        </div>
      </div>

      <nav className="flex-1 space-y-1 p-3" aria-label="Primary navigation">
        {NAV_ITEMS.map(({ to, label, icon: Icon }) => {
          const active = isRouteActive(to);
          return (
            <Link
              key={to}
              to={to}
              onClick={() => setMobileOpen(false)}
              className={cn(
                "flex items-center gap-2.5 rounded-md px-3 py-2 text-xs font-medium transition-colors",
                active
                  ? "bg-primary/12 text-primary"
                  : "text-muted-foreground hover:bg-muted/60 hover:text-foreground"
              )}
            >
              <Icon className="h-4 w-4 shrink-0" aria-hidden="true" />
              <span>{label}</span>
            </Link>
          );
        })}
      </nav>

      <div className="border-t border-border p-3 text-[11px] text-muted-foreground">
        <div className="flex items-center justify-between">
          <span>API Status</span>
          {healthError ? (
            <Badge variant="destructive">Offline</Badge>
          ) : health ? (
            <Badge
              variant="outline"
              className="border-emerald-200 bg-emerald-50 text-emerald-800 dark:border-emerald-800/60 dark:bg-emerald-950/60 dark:text-emerald-300"
            >
              <Activity className="h-3 w-3" aria-hidden="true" />
              {health.status}
            </Badge>
          ) : (
            <Badge variant="outline">Checking...</Badge>
          )}
        </div>
      </div>
    </div>
  );

  return (
    <div className="flex min-h-screen bg-background text-foreground">
      {/* Desktop Sidebar */}
      <aside className="hidden w-60 shrink-0 border-r border-border bg-card lg:block">
        <div className="sticky top-0 h-screen">{sidebarContent}</div>
      </aside>

      {/* Mobile Drawer */}
      {mobileOpen && (
        <div className="fixed inset-0 z-50 flex lg:hidden">
          <div
            className="fixed inset-0 bg-slate-900/50 backdrop-blur-xs"
            onClick={() => setMobileOpen(false)}
          />
          <aside className="relative z-10 w-64 border-r border-border bg-card shadow-xl">
            <button
              type="button"
              aria-label="Close navigation"
              onClick={() => setMobileOpen(false)}
              className="absolute top-3.5 right-3 cursor-pointer rounded-md p-1 text-muted-foreground hover:bg-muted"
            >
              <X className="h-4 w-4" />
            </button>
            {sidebarContent}
          </aside>
        </div>
      )}

      {/* Main Column */}
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="sticky top-0 z-30 flex h-14 items-center justify-between gap-3 border-b border-border bg-card/85 px-4 backdrop-blur-md lg:px-6">
          <div className="flex items-center gap-3">
            <button
              type="button"
              aria-label="Open navigation"
              onClick={() => setMobileOpen(true)}
              className="cursor-pointer rounded-md p-1.5 text-muted-foreground hover:bg-muted lg:hidden"
            >
              <Menu className="h-5 w-5" />
            </button>

            {killSwitch?.active ? (
              <div className="flex items-center gap-1.5 rounded-md border border-red-200 bg-red-50 px-2.5 py-1 text-xs font-semibold text-[#B91C1C] dark:border-red-800/60 dark:bg-red-950/60 dark:text-red-300">
                <ShieldAlert className="h-3.5 w-3.5" aria-hidden="true" />
                <span>KILL SWITCH ACTIVE</span>
              </div>
            ) : (
              <div className="hidden items-center gap-1.5 text-xs text-muted-foreground sm:flex">
                <span className="h-2 w-2 rounded-full bg-emerald-500" aria-hidden="true" />
                <span>Fleet Execution Armed</span>
              </div>
            )}
          </div>

          <div className="flex items-center gap-2.5">
            <button
              type="button"
              onClick={cycleTheme}
              aria-label={`Theme: ${theme}. Click to switch.`}
              title={`Theme: ${theme}`}
              className="inline-flex h-8 cursor-pointer items-center gap-1.5 rounded-md border border-border bg-card px-2.5 text-xs font-medium text-foreground transition-colors hover:bg-muted/60 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
            >
              {theme === "light" ? (
                <Sun className="h-3.5 w-3.5" aria-hidden="true" />
              ) : theme === "dark" ? (
                <Moon className="h-3.5 w-3.5" aria-hidden="true" />
              ) : (
                <Monitor className="h-3.5 w-3.5" aria-hidden="true" />
              )}
              <span className="hidden capitalize sm:inline">{theme}</span>
            </button>

            <span className="hidden text-xs text-muted-foreground sm:inline">Role:</span>
            <Select
              value={identity.actorRole}
              onValueChange={(val) =>
                setIdentity({
                  actorId: `${val.toLowerCase()}-web`,
                  actorRole: val as ActorRole,
                })
              }
            >
              <SelectTrigger className="h-8 w-32 text-xs" aria-label="Select actor role">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {ROLES.map((r) => (
                  <SelectItem key={r} value={r}>
                    {r}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        </header>

        <main className="mx-auto w-full max-w-[1440px] flex-1 p-4 lg:p-6">{children}</main>
      </div>
    </div>
  );
}
