// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.CommandLine;
using System.Text.Json;
using UwpMigration.Workflow;
using UwpMigration.Mechanical;

namespace WinAppMigration.Cli.Pipelines.Uwp;

internal sealed class UwpDevCommand : Command
{
    internal UwpDevCommand(IWinAppProcessRunner processRunner) :
        base("dev", "Build, launch and debug after the first TODO implementation pass.")
    {
        foreach (var operation in new[] { "build", "run" })
            Subcommands.Add(CreateCommand(operation, processRunner));
    }

    private static Command CreateCommand(string operation, IWinAppProcessRunner processRunner)
    {
        var command = new Command(operation, $"Development {operation} with saved diagnostics.");
        var target = new Argument<DirectoryInfo>("target");
        target.AcceptExistingOnly();
        var executable = new Option<string?>("--winapp");
        var configuration = new Option<string?>("--configuration");
        var architecture = new Option<string?>("--architecture");
        var runtime = new Option<string?>("--runtime");
        var framework = new Option<string?>("--framework");
        var properties = new Option<string[]>("--property") { AllowMultipleArgumentsPerToken = false };
        var debug = new Option<bool>("--debug-output");
        command.Arguments.Add(target);
        command.Options.Add(executable);
        command.Options.Add(configuration);
        command.Options.Add(architecture);
        command.Options.Add(runtime);
        command.Options.Add(framework);
        command.Options.Add(properties);
        if (operation == "run")
            command.Options.Add(debug);
        command.SetAction(async (result, token) =>
        {
            try
            {
                var runner = new UwpDevelopmentRunner(processRunner);
                var winApp = result.GetValue(executable) ??
                    Environment.GetEnvironmentVariable("WINAPP_MIGRATE_WINAPP_PATH") ?? "winapp";
                var options = new DevelopmentOptions
                {
                    WinAppExecutable = winApp,
                    Configuration = result.GetValue(configuration),
                    Architecture = result.GetValue(architecture),
                    Runtime = result.GetValue(runtime),
                    Framework = result.GetValue(framework),
                    Properties = result.GetValue(properties) ?? []
                };
                var receipt = operation == "build"
                    ? await runner.BuildAsync(result.GetValue(target)!, options, token)
                    : await runner.RunAsync(result.GetValue(target)!, options, result.GetValue(debug), token);
                Console.Out.WriteLine(JsonSerializer.Serialize(receipt, UwpWorkspaceStore.JsonOptions));
                return receipt.Success ? 0 : receipt.ExitCode == 0 ? 1 : receipt.ExitCode;
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidDataException or IOException or
                UnauthorizedAccessException or MigrationReportLockException)
            {
                Console.Out.WriteLine(JsonSerializer.Serialize(new { status = "error", error = exception.Message },
                    UwpWorkspaceStore.JsonOptions));
                return 1;
            }
        });
        return command;
    }
}
