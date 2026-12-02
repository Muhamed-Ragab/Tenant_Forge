using TenantForge.Cli.Commands;

if (args.Length >= 2 &&
    string.Equals(args[0], "plan", StringComparison.OrdinalIgnoreCase) &&
    string.Equals(args[1], "lint", StringComparison.OrdinalIgnoreCase))
{
    return await PlanLintCommand.ExecuteAsync(args[2..]);
}

return await OperatorCommands.ExecuteAsync(args);
