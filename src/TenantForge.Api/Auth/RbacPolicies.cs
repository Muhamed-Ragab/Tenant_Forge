using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace TenantForge.Api.Auth;

public static class RbacPolicies
{
    public const string Viewer = "Viewer";
    public const string Operator = "Operator";
    public const string Approver = "Approver";
    public const string Publisher = "Publisher";
    public const string Admin = "Admin";

    public const string RequireViewer = "RequireViewer";
    public const string RequireOperator = "RequireOperator";
    public const string RequireApprover = "RequireApprover";
    public const string RequirePublisher = "RequirePublisher";
    public const string RequireAdmin = "RequireAdmin";

    public static void Configure(AuthorizationOptions options)
    {
        options.AddPolicy(RequireViewer, p => p.RequireRole(Viewer, Operator, Approver, Publisher, Admin));
        options.AddPolicy(RequireOperator, p => p.RequireRole(Operator, Admin));
        options.AddPolicy(RequireApprover, p => p.RequireRole(Approver, Admin));
        options.AddPolicy(RequirePublisher, p => p.RequireRole(Publisher, Admin));
        options.AddPolicy(RequireAdmin, p => p.RequireRole(Admin));
    }

    public static string GetActorId(HttpContext context)
        => context.User.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? context.User.Identity?.Name
           ?? context.Request.Headers["X-Actor-Id"].FirstOrDefault()
           ?? "anonymous";

    public static string GetActorRole(HttpContext context)
        => context.User.FindFirstValue(ClaimTypes.Role)
           ?? context.Request.Headers["X-Actor-Role"].FirstOrDefault()
           ?? Operator;

    public static string GetCorrelationId(HttpContext context)
        => context.Request.Headers["X-Correlation-Id"].FirstOrDefault()
           ?? context.TraceIdentifier;
}
