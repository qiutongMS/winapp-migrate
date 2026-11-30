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
        : base("uwp", "EXPERIMENT T: repair-first migration and explicit target acceptance; source/UIA diagnostics disabled.")
    {
        Subcommands.Add(new MigrateCommand(engine));
        Subcommands.Add(new MigrateVerifyCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(
            new MigrateProjectItemDecisionCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(new UwpSourceCommand(enforcementProcessRunner));
        Subcommands.Add(new UwpDevCommand(enforcementProcessRunner));
        Subcommands.Add(new UwpTodoCommand(
            enforcementProcessRunner as IWindowOwnerResolver ??
            WindowsWindowOwnerResolver.Instance));
        Subcommands.Add(new UwpEnforceCommand(enforcementProcessRunner));
    }
}
