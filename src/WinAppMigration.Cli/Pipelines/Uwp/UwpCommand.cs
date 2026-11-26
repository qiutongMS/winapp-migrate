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
        : base("uwp", "EXPERIMENT: mechanical migration and TODO repair guidance only; no machine closure.")
    {
        Subcommands.Add(new MigrateCommand(engine));
        Subcommands.Add(new MigrateVerifyCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(
            new MigrateProjectItemDecisionCommand(msBuildProjectItemEvaluator));
        Subcommands.Add(new UwpTodoCommand(
            enforcementProcessRunner as IWindowOwnerResolver ??
            WindowsWindowOwnerResolver.Instance));
    }
}
