// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using System.Text.Json;

namespace UwpMigration.Mechanical.Tests;

public partial class MigrateCommandTests
{
    [TestMethod]
    [DataRow("object Use() => Window.Current.Compositor;", "use-owned-compositor")]
    [DataRow("void Use(object root) { _ = Window.Current.Content; Window.Current.Content = root; Window.Current.Activate(); }", "bind-window-content-and-activation")]
    [DataRow("void Use() { _ = Window.Current.Dispatcher; _ = Window.Current.DispatcherQueue; }", "resolve-window-dispatcher-owner")]
    [DataRow("object Use() => Window.Current.CoreWindow.Dispatcher;", "resolve-window-dispatcher-owner")]
    [DataRow("bool Use() => Window.Current.CoreWindow.Dispatcher.HasThreadAccess;", "resolve-window-dispatcher-owner")]
    [DataRow("object Use() => Window.Current.CoreWindow.GetKeyState(0);", "pass-owning-window,use-app-window-or-xaml-root")]
    [DataRow("object Use() => Window.Current;", "pass-owning-window,use-app-window-or-xaml-root")]
    public async Task Migrate_WindowingGuidanceSelectsOnlyDetectedOperations(string body, string expectedStrategies)
    {
        using var report = await MigrateWindowingReportAsync("WindowingOperations", body + """

            string Example = "Window.Current.Content; Window.Current.DispatcherQueue";
            // Window.Current.Compositor; Window.Current.Activate();
            """);
        var todo = WindowingTodo(report);
        var guidance = todo.GetProperty("guidance");
        CollectionAssert.AreEqual(expectedStrategies.Split(','), WindowingStrategyIds(guidance));
        Assert.AreEqual("window-current-requires-explicit-owner", guidance.GetProperty("reasonCode").GetString());
        Assert.IsFalse(guidance.GetProperty("facts").ToString().Contains("window-current-initializers", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Migrate_WindowingGuidanceCombinesGroupsWithoutChangingBoundsOrSource()
    {
        var source = await CreateUwpSourceAsync("MixedWindowing");
        const string text = """
            using W = Windows.UI.Xaml.Window;
            class Consumer
            {
                void Use()
                {
                    _ = W.Current.Compositor;
                    _ = W.Current.Content;
                    W.Current.Activate();
                    _ = W.Current.DispatcherQueue;
                    _ = W.Current.Title;
                    _ = W.Current.Bounds.Width;
                }
            }
            """;
        await WriteAsync(source, "Consumer.cs", text);
        var (target, exit, output) = await MigrateAsync(source, "mixed-windowing-output", "MixedWindowing");
        Assert.AreEqual(0, exit, output);
        using var report = await ReadReportAsync(target);
        var todo = WindowingTodo(report);
        CollectionAssert.AreEqual(new[]
        {
            "use-owned-compositor", "bind-window-content-and-activation", "resolve-window-dispatcher-owner",
            "pass-owning-window", "use-app-window-or-xaml-root"
        }, WindowingStrategyIds(todo.GetProperty("guidance")));
        Assert.AreEqual(5, todo.GetProperty("locations").GetArrayLength());
        Assert.AreEqual(1, report.RootElement.GetProperty("todos").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == "UWMIG008").GetProperty("locations").GetArrayLength());
        Assert.AreEqual(text, await ReadAsync(source, "Consumer.cs"));
        var migrated = await ReadAsync(target, "Consumer.cs");
        StringAssert.Contains(migrated, "W.Current.Compositor");
        StringAssert.Contains(migrated, "W.Current.Activate()");
        Assert.IsFalse(migrated.Contains("App.MainWindow", StringComparison.Ordinal));
        foreach (var fact in todo.GetProperty("guidance").GetProperty("facts").EnumerateArray())
            foreach (var location in fact.GetProperty("locations").EnumerateArray())
            {
                var file = location.GetProperty("path").GetString()!.Replace('/', Path.DirectorySeparatorChar);
                var lines = (await ReadAsync(target, file)).Split('\n');
                StringAssert.Contains(lines[location.GetProperty("line").GetInt32() - 1], "Current");
            }
    }

    [TestMethod]
    public async Task Migrate_WindowingGuidanceDistinguishesInitializersFromDeferredBodies()
    {
        using var report = await MigrateWindowingReportAsync("WindowingInitializers", """
            static object StaticEasing = Window.Current.Compositor;
            object InstanceEasing = Window.Current.Compositor;
            static object PropertyEasing { get; } = Window.Current.Compositor;
            static System.Func<object> Later = () => Window.Current.Compositor;
            object Use() => Window.Current.Compositor;
            """);
        var todo = WindowingTodo(report);
        var guidance = todo.GetProperty("guidance");
        var initializer = guidance.GetProperty("facts").EnumerateArray()
            .Single(fact => fact.GetProperty("id").GetString() == "window-current-initializers");
        StringAssert.Contains(initializer.GetProperty("summary").GetString(), "3 site(s): 2 static, 1 instance");
        StringAssert.Contains(guidance.GetProperty("candidateStrategies")[0].GetProperty("actions").ToString(),
            "Do not blindly substitute App.MainWindow or move every operation to Loaded");
        Assert.AreEqual(5, todo.GetProperty("locations").GetArrayLength());
        Assert.AreEqual(2, initializer.GetProperty("locations").GetArrayLength());
    }

    [TestMethod]
    public async Task Migrate_WindowingGuidanceDoesNotTreatFieldLambdasAsImmediateInitialization()
    {
        using var report = await MigrateWindowingReportAsync("DeferredWindowing", """
            static System.Func<object> Later = () => Window.Current.Compositor;
            object Use()
            {
                object Local() => Window.Current.Compositor;
                return Local();
            }
            """);
        var guidance = WindowingTodo(report).GetProperty("guidance");
        Assert.IsFalse(guidance.GetProperty("facts").EnumerateArray()
            .Any(fact => fact.GetProperty("id").GetString() == "window-current-initializers"));
        Assert.IsFalse(guidance.GetProperty("candidateStrategies").ToString().Contains("move every operation to Loaded", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Migrate_WindowingGuidanceBoundsExamplesWithoutDroppingLocations()
    {
        var calls = string.Join("\n", Enumerable.Range(0, 35).Select(index => $"void Use{index}() {{ _ = Window.Current.Compositor; }}"));
        using var report = await MigrateWindowingReportAsync("BoundedWindowing", calls);
        var todo = WindowingTodo(report);
        var facts = todo.GetProperty("guidance").GetProperty("facts").EnumerateArray().ToArray();
        var operation = facts.Single(fact => fact.GetProperty("id").GetString() == "window-current-use:Composition");
        Assert.AreEqual(35, todo.GetProperty("locations").GetArrayLength());
        Assert.AreEqual(2, operation.GetProperty("locations").GetArrayLength());
        StringAssert.Contains(operation.GetProperty("summary").GetString(), "showing 2 of 35");
        StringAssert.Contains(facts.Single(fact => fact.GetProperty("id").GetString() == "window-current-use-scope")
            .GetProperty("summary").GetString(), "all 35 detected site(s)");
    }

    private async Task<JsonDocument> MigrateWindowingReportAsync(string name, string body)
    {
        var source = await CreateUwpSourceAsync(name);
        await WriteAsync(source, "Consumer.cs", "using Windows.UI.Xaml;\nclass Consumer {\n" + body + "\n}");
        var (target, exit, output) = await MigrateAsync(source, name + "-output", name);
        Assert.AreEqual(0, exit, output);
        return await ReadReportAsync(target);
    }

    private static JsonElement WindowingTodo(JsonDocument report) => report.RootElement.GetProperty("todos").EnumerateArray()
        .Single(todo => todo.GetProperty("id").GetString() == "UWMIG007");

    private static string[] WindowingStrategyIds(JsonElement guidance) => guidance.GetProperty("candidateStrategies").EnumerateArray()
        .Select(strategy => strategy.GetProperty("id").GetString()!).ToArray();
}
