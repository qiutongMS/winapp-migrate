// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.CommandLine;
using UwpMigration.Mechanical;
using WinAppMigration.Enforcement;

namespace WinAppMigration.Cli.Pipelines.Uwp;

internal sealed class UwpCommand : Command
{
    public UwpCommand(
        MechanicalMigration.Engine engine,
        IMsBuildProjectItemEvaluator msBuildProjectItemEvaluator,
        IEnforcementProcessRunner enforcementProcessRunner)
        : base("uwp", "EXPERIMENT M: mechanical migration, TODO bookkeeping and development; no machine acceptance or source/UIA diagnostics.")
    {
        Subcommands.Add(new MigrateCommand(engine));
        Subcommands.Add(new MigrateVerifyCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(
            new MigrateProjectItemDecisionCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(new UwpDevCommand(enforcementProcessRunner));
        Subcommands.Add(new UwpTodoCommand(
            enforcementProcessRunner as IWindowOwnerResolver ??
            WindowsWindowOwnerResolver.Instance));
    }
}
