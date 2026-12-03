import { useState } from "react";
import { useAuditEvents } from "@/hooks/useControlPlaneQueries";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Input } from "@/components/ui/input";
import { Badge } from "@/components/ui/badge";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";

export function AuditPage() {
  const { data: events = [], isLoading } = useAuditEvents();
  const [search, setSearch] = useState("");

  const filtered = events.filter(
    (e) =>
      e.action.toLowerCase().includes(search.toLowerCase()) ||
      e.actorId.toLowerCase().includes(search.toLowerCase()) ||
      e.subjectType.toLowerCase().includes(search.toLowerCase())
  );

  return (
    <div className="space-y-6">
      <div>
        <h1 className="text-xl font-bold tracking-tight text-foreground">Audit Trail</h1>
        <p className="text-xs text-muted-foreground">
          Append-only security and operational audit log with correlation IDs.
        </p>
      </div>

      <Card>
        <CardHeader className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <CardTitle>Audit Events ({filtered.length})</CardTitle>
            <CardDescription>Most recent 100 control-plane events.</CardDescription>
          </div>
          <Input
            placeholder="Filter by action, actor, or subject..."
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            className="h-8 w-full sm:w-64"
          />
        </CardHeader>
        <CardContent>
          {isLoading ? (
            <p className="py-8 text-center text-xs text-muted-foreground">Loading audit events...</p>
          ) : filtered.length === 0 ? (
            <p className="py-8 text-center text-xs text-muted-foreground">No audit events found.</p>
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <TableHead>Occurred At</TableHead>
                  <TableHead>Actor</TableHead>
                  <TableHead>Action</TableHead>
                  <TableHead>Subject</TableHead>
                  <TableHead>Correlation ID</TableHead>
                  <TableHead>Reason</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {filtered.map((ev) => (
                  <TableRow key={ev.id}>
                    <TableCell className="whitespace-nowrap text-muted-foreground">
                      {new Date(ev.occurredAt).toLocaleString()}
                    </TableCell>
                    <TableCell>
                      <span className="font-medium">{ev.actorId}</span>{" "}
                      <Badge variant="outline">{ev.actorRole}</Badge>
                    </TableCell>
                    <TableCell className="font-semibold">{ev.action}</TableCell>
                    <TableCell className="font-mono text-[11px]">
                      {ev.subjectType}:{ev.subjectId.slice(0, 8)}
                    </TableCell>
                    <TableCell className="font-mono text-[11px] text-muted-foreground">
                      {ev.correlationId.slice(0, 12)}
                    </TableCell>
                    <TableCell className="text-muted-foreground">{ev.reason ?? "—"}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </CardContent>
      </Card>
    </div>
  );
}
