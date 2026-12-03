using System.CommandLine;
using WinAppMigration.Cli;
using WinAppMigration.Cli.Pipelines.Uwp;
using UwpMigration.Mechanical;
using UwpMigration.Workflow;

StandardHandleInheritance.Disable();

var processRunner = new ProcessRunner();
var evaluator = new MsBuildProjectItemEvaluator(processRunner);
var engine = new MechanicalMigration.Engine(processRunner, evaluator);
var winAppProcessRunner = new WinAppProcessRunner();

var root = new RootCommand(
    "Migration pipelines for moving applications to WinUI 3 and the Windows App SDK.");
root.Subcommands.Add(
    new UwpCommand(engine, evaluator, winAppProcessRunner));

var parseResult = root.Parse(args);
return await parseResult.InvokeAsync(
    parseResult.InvocationConfiguration,
    CancellationToken.None);
