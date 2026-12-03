using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using TenantForge.Api.Auth;
using TenantForge.Api.Middleware;
using TenantForge.Application.Abstractions;
using TenantForge.Application.Rollouts;
using TenantForge.Contracts.Operations;
using TenantForge.Contracts.Plans;
using TenantForge.Domain.Entities;
using TenantForge.Domain.Enums;
using TenantForge.Domain.ValueObjects;
using TenantForge.Persistence;

namespace TenantForge.Api.Endpoints;

public static class RunEndpoints
{
    public static IEndpointRouteBuilder MapRunEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/runs")
            .WithTags("Runs")
            .AddEndpointFilter<IdempotencyEndpointFilter>();

        group.MapGet("/", ListRuns).WithName("ListRuns");
        group.MapPost("/", CreateRun).WithName("CreateRun");
        group.MapGet("/{runId:guid}", GetRun).WithName("GetRun");
        group.MapGet("/{runId:guid}/targets", ListRunTargets).WithName("ListRunTargets");
        group.MapPost("/{runId:guid}/canary-approve", ApproveCanary).WithName("ApproveCanary");
        group.MapPost("/{runId:guid}/pause", PauseRun).WithName("PauseRun");
        group.MapPost("/{runId:guid}/resume", ResumeRun).WithName("ResumeRun");
        group.MapPost("/{runId:guid}/abort", AbortRun).WithName("AbortRun");
        group.MapPost("/{runId:guid}/accept-exceptions", AcceptRunExceptions).WithName("AcceptRunExceptions");

        return app;
    }

    private static async Task<Ok<PagedResult<RunStatusDto>>> ListRuns(
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);

        var allRuns = (await db.MigrationRuns
            .AsNoTracking()
            .ToListAsync(ct)
            .ConfigureAwait(false))
            .OrderByDescending(r => r.CreatedAt)
            .ToList();

        var totalCount = allRuns.Count;
        var runs = allRuns
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToList();

        if (runs.Count == 0)
        {
            return TypedResults.Ok(PagedResult<RunStatusDto>.Create([], normalizedPage, normalizedPageSize, totalCount));
        }

        var runIds = runs.Select(r => r.Id).ToList();
        var counts = await db.TenantMigrationTargets
            .AsNoTracking()
            .Where(t => runIds.Contains(t.MigrationRunId))
            .GroupBy(t => new { t.MigrationRunId, t.Status })
            .Select(g => new { g.Key.MigrationRunId, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        var result = runs.Select(run =>
        {
            var runCounts = counts.Where(c => c.MigrationRunId == run.Id).ToList();
            int CountOf(TargetStatus s) => runCounts.FirstOrDefault(c => c.Status == s)?.Count ?? 0;

            return new RunStatusDto(
                run.Id.Value,
                run.MigrationPlanId.Value,
                run.Status.ToString(),
                run.RowVersion,
                run.MaxParallelism,
                run.PauseReason,
                run.CreatedAt,
                run.StartedAt,
                run.CompletedAt,
                runCounts.Sum(c => c.Count),
                CountOf(TargetStatus.Succeeded),
                CountOf(TargetStatus.Failed),
                CountOf(TargetStatus.BlockedByDrift),
                CountOf(TargetStatus.Quarantined));
        }).ToList();

        return TypedResults.Ok(PagedResult<RunStatusDto>.Create(result, normalizedPage, normalizedPageSize, totalCount));
    }

    private static async Task<Results<Ok<PagedResult<RunTargetDto>>, NotFound>> ListRunTargets(
        Guid runId,
        ControlPlaneDbContext db,
        int page = 1,
        int pageSize = 50,
        CancellationToken ct = default)
    {
        var normalizedPage = Math.Max(1, page);
        var normalizedPageSize = Math.Clamp(pageSize, 1, 200);
        if (runId == Guid.Empty)
        {
            return TypedResults.NotFound();
        }

        var id = new RunId(runId);
        var exists = await db.MigrationRuns.AsNoTracking().AnyAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (!exists)
        {
            return TypedResults.NotFound();
        }

        var query =
            from target in db.TenantMigrationTargets.AsNoTracking()
            join tenant in db.Tenants.AsNoTracking() on target.TenantId equals tenant.Id
            where target.MigrationRunId == id
            orderby target.Ring, target.BatchNumber, tenant.Slug
            select new RunTargetDto(
                target.Id.Value,
                target.TenantId.Value,
                tenant.Slug.Value,
                target.HostKey.Value,
                target.Ring,
                target.BatchNumber,
                target.Status.ToString(),
                target.AttemptCount,
                target.LeaseOwner,
                target.LeaseEpoch.Value,
                target.LastErrorClass != null ? target.LastErrorClass.ToString() : null,
                target.LastSqlState,
                target.SanitizedErrorMessage,
                target.StartedAt,
                target.CompletedAt,
                target.UpdatedAt);

        var totalCount = await query.CountAsync(ct).ConfigureAwait(false);
        var targets = await query
            .Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize)
            .ToListAsync(ct)
            .ConfigureAwait(false);

        return TypedResults.Ok(PagedResult<RunTargetDto>.Create(targets, normalizedPage, normalizedPageSize, totalCount));
    }

    private static async Task<Results<Created<RunStatusDto>, ProblemHttpResult>> CreateRun(
        CreateRunRequest request,
        ControlPlaneDbContext db,
        RunCreationValidator validator,
        TimeProvider timeProvider,
        HttpContext http,
        CancellationToken ct)
    {
        var planId = new PlanId(request.PlanId);
        var plan = await db.MigrationPlans.SingleOrDefaultAsync(p => p.Id == planId, ct).ConfigureAwait(false);
        if (plan is null)
        {
            return TypedResults.Problem("Migration plan not found.", statusCode: 404);
        }

        var hasApproval = await db.PlanApprovals.AnyAsync(a => a.PlanId == planId, ct).ConfigureAwait(false);
        var lintReport = JsonSerializer.Deserialize<PlanLintResponse>(plan.LintReportJson);
        var lintPassed = lintReport?.Passed ?? true;

        var tenantsQuery = db.Tenants.Where(t => t.Status == TenantStatus.Active || t.Status == TenantStatus.Adopting);
        if (request.TenantIds is { Count: > 0 })
        {
            var idSet = request.TenantIds.Select(id => new TenantId(id)).ToList();
            tenantsQuery = tenantsQuery.Where(t => idSet.Contains(t.Id));
        }

        var tenants = await tenantsQuery.OrderBy(t => t.Slug).ToListAsync(ct).ConfigureAwait(false);
        var validation = await validator.ValidateAsync(plan, hasApproval, lintPassed, tenants, ct).ConfigureAwait(false);
        if (!validation.IsValid)
        {
            return TypedResults.Problem(validation.ErrorMessage, statusCode: 400);
        }

        var now = timeProvider.GetUtcNow();
        var run = new MigrationRun(
            RunId.New(),
            plan.Id,
            RbacPolicies.GetActorId(http),
            request.MaxParallelism,
            TimeoutPolicy.Default,
            BreakerPolicy.Default,
            RolloutPolicy.Default,
            now,
            request.IncludeNewTenants);

        run.StartCanary(lintPassed, true, !plan.RequiresApproval || hasApproval, false, tenants.Count, now);

        db.MigrationRuns.Add(run);
        for (var i = 0; i < tenants.Count; i++)
        {
            var ring = i == 0 ? 0 : 1;
            db.TenantMigrationTargets.Add(new TenantMigrationTarget(
                TargetId.New(),
                run.Id,
                tenants[i].Id,
                tenants[i].HostKey,
                ring,
                batchNumber: 0,
                now,
                now));
        }

        db.AuditEvents.Add(new AuditEvent(
            AuditEventId.New(),
            now,
            RbacPolicies.GetActorId(http),
            RbacPolicies.GetActorRole(http),
            "RunCreated",
            "MigrationRun",
            run.Id.ToString(),
            RbacPolicies.GetCorrelationId(http)));

        await db.SaveChangesAsync(ct).ConfigureAwait(false);

        http.Response.Headers.ETag = ETagHelper.FormatETag(run.RowVersion);
        var dto = new RunStatusDto(
            run.Id.Value,
            run.MigrationPlanId.Value,
            run.Status.ToString(),
            run.RowVersion,
            run.MaxParallelism,
            run.PauseReason,
            run.CreatedAt,
            run.StartedAt,
            run.CompletedAt,
            tenants.Count,
            0,
            0,
            0,
            0);

        return TypedResults.Created($"/api/v1/runs/{run.Id.Value}", dto);
    }

    private static async Task<Results<Ok<RunStatusDto>, NotFound>> GetRun(
        Guid runId,
        ControlPlaneDbContext db,
        HttpContext http,
        CancellationToken ct)
    {
        if (runId == Guid.Empty)
        {
            return TypedResults.NotFound();
        }

        var id = new RunId(runId);
        var run = await db.MigrationRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct).ConfigureAwait(false);
        if (run is null)
        {
            return TypedResults.NotFound();
        }

        var counts = await db.TenantMigrationTargets
            .AsNoTracking()
            .Where(t => t.MigrationRunId == id)
            .GroupBy(t => t.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct)
            .ConfigureAwait(false);

        int CountOf(TargetStatus s) => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0;

        http.Response.Headers.ETag = ETagHelper.FormatETag(run.RowVersion);
        return TypedResults.Ok(new RunStatusDto(
            run.Id.Value,
            run.MigrationPlanId.Value,
            run.Status.ToString(),
            run.RowVersion,
            run.MaxParallelism,
            run.PauseReason,
            run.CreatedAt,
            run.StartedAt,
            run.CompletedAt,
            counts.Sum(c => c.Count),
            CountOf(TargetStatus.Succeeded),
            CountOf(TargetStatus.Failed),
            CountOf(TargetStatus.BlockedByDrift),
            CountOf(TargetStatus.Quarantined)));
    }

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> ApproveCanary(
        Guid runId,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => ExecuteOpAsync(
            ops.ApproveCanaryAsync(
                runId,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                ETagHelper.ParseIfMatchRowVersion(http.Request),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> PauseRun(
        Guid runId,
        ReasonRequest request,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => ExecuteOpAsync(
            ops.PauseRunAsync(
                runId,
                request.Reason,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                ETagHelper.ParseIfMatchRowVersion(http.Request),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> ResumeRun(
        Guid runId,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => ExecuteOpAsync(
            ops.ResumeRunAsync(
                runId,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                ETagHelper.ParseIfMatchRowVersion(http.Request),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> AbortRun(
        Guid runId,
        ReasonRequest request,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => ExecuteOpAsync(
            ops.AbortRunAsync(
                runId,
                request.Reason,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                ETagHelper.ParseIfMatchRowVersion(http.Request),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    private static Task<Results<Ok<OperationResult>, ProblemHttpResult>> AcceptRunExceptions(
        Guid runId,
        ReasonRequest request,
        IOperationsService ops,
        HttpContext http,
        CancellationToken ct)
        => ExecuteOpAsync(
            ops.AcceptRunExceptionsAsync(
                runId,
                request.Reason,
                RbacPolicies.GetActorId(http),
                RbacPolicies.GetActorRole(http),
                ETagHelper.ParseIfMatchRowVersion(http.Request),
                RbacPolicies.GetCorrelationId(http),
                ct),
            http);

    internal static async Task<Results<Ok<OperationResult>, ProblemHttpResult>> ExecuteOpAsync(
        Task<OperationResult> task,
        HttpContext http)
    {
        var res = await task.ConfigureAwait(false);
        if (!res.Succeeded)
        {
            return TypedResults.Problem(res.ErrorMessage, statusCode: res.StatusCode);
        }

        if (res.NewRowVersion.HasValue)
        {
            http.Response.Headers.ETag = ETagHelper.FormatETag(res.NewRowVersion.Value);
        }

        return TypedResults.Ok(res);
    }
}
