// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Contracts;

namespace UwpMigration.Mechanical;

public static partial class MechanicalMigration
{
    public sealed partial class Engine
    {
        private static MigrationTodo CreateAppResourcesTodo(
            IReadOnlyList<string> preservedStartup,
            bool hasSourceProject)
        {
            var locations = PreservedAppLocations(
                preservedStartup,
                path => path.EndsWith(
                    "App.xaml",
                    StringComparison.OrdinalIgnoreCase));
            return new MigrationTodo
            {
                Id = "UWMIG001",
                Category = "app-resources",
                Priority = "required",
                Summary =
                    "Merge application resources from the preserved UWP App.xaml",
                Reason =
                    "The target-owned WinUI App.xaml cannot be overwritten by the UWP file, so source resources require an explicit merge.",
                Locations = locations,
                AffectedFeatures = ["application-resources"],
                TouchSet = new MigrationTodoTouchSet
                {
                    Paths = ["App.xaml"],
                    ConflictKeys = ["app-resources"]
                },
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "preserved-uwp-resource-contract-requires-merge",
                    Facts = locations.Select(location =>
                        new MigrationGuidanceFact
                        {
                            Id =
                                $"preserved-resource-reference:{location.Path}",
                            Summary =
                                $"The source application resource file is preserved at {location.Path}; its keys and merged dictionaries must be mapped into target App.xaml.",
                            Locations = [location]
                        }).Append(new MigrationGuidanceFact
                        {
                            Id = "target-resource-ownership",
                            Summary = hasSourceProject
                            ? "The target template owns App.xaml; dependency preparation may proceed independently, while integrated resource lookup verification waits for dependency integration."
                            : "The target template owns App.xaml."
                        }).ToList(),
                    Classification = new MigrationGuidanceClassification
                    {
                        Status = "confirmed",
                        Summary =
                            "The preserved App.xaml proves an application resource contract that must be merged without replacing the target bootstrap.",
                        Candidates =
                        [
                            new()
                            {
                                Type = "resource-merge",
                                Confidence = "high",
                                Reason =
                                    "App.xaml commonly owns application resource dictionaries and theme resources."
                            }
                        ],
                        DiscriminatingTests =
                        [
                            "Compare source and target App resources by key, merged-dictionary URI, and override order.",
                            "Resolve consumed application resources from the launched target."
                        ]
                    },
                    CandidateStrategiesExhaustive = false,
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "merge-resource-contract",
                            Summary =
                                "Merge source application resources into the target-owned WinUI App resource graph.",
                            Actions =
                            [
                                "Inventory source App.xaml resources and merged dictionaries.",
                                "Port only resources used by the migrated target and preserve lookup keys and ordering."
                            ],
                            Preconditions =
                            [
                                "The source resource key, URI, and override ordering are known."
                            ],
                            Risks =
                            [
                                "Changing dictionary order can alter resource resolution or theme overrides."
                            ]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not overwrite target App.xaml with the preserved UWP file.",
                        "Do not drop source resource dictionaries because the target launches without them.",
                        "Do not treat a successful build as proof that resource lookup and precedence are preserved."
                    ],
                    CompletionConditions =
                    [
                        "Every source application resource consumed by a reachable target state resolves with equivalent precedence.",
                        "The actual inventoried startup surface resolves the required application resources."
                    ],
                    CompletionChecks =
                    [
                        new()
                        {
                            Id = "source-resource-contract-review",
                            Summary = "Review resource lookup, theme and override precedence separately from visual structure.",
                            VerificationKind = "todo-resolution-evidence", Target = "UWMIG001", Expected = "terminal-with-evidence"
                        },
                        new()
                        {
                            Id = "app-resource-replay-passed",
                            Summary =
                                "Bind the actual inventoried startup surface that exposes the required application resources.",
                            VerificationKind = "surface-binding",
                            Target = "UWMIG001",
                            Expected = "passed",
                            AssertionIds = ["target-reachable", "uia-structure-match"]
                        }
                    ]
                }
            };
        }

        private static MigrationTodo CreateStartupLifecycleTodo(
            IReadOnlyList<string> preservedStartup,
            bool hasSourceProject)
        {
            var locations = PreservedAppLocations(
                preservedStartup,
                path => path.EndsWith(
                    "App.xaml.cs",
                    StringComparison.OrdinalIgnoreCase) || Path.GetFileName(path).StartsWith("MainWindow.xaml", StringComparison.OrdinalIgnoreCase));
            return new MigrationTodo
            {
                Id = "UWMIG004",
                Category = "startup-lifecycle",
                Priority = "required",
                Summary =
                    "Port startup, activation and window content from preserved UWP startup definitions",
                Reason =
                    "The target-owned desktop bootstrap cannot be replaced by UWP startup files. Source MainWindow may be a Page rather than a desktop Window; preserve its content and callers through an explicit target-owned integration/rename, including coordinated x:Class/code-behind identity, without discarding source intent.",
                Locations = locations,
                AffectedFeatures = ["application-startup"],
                TouchSet = new MigrationTodoTouchSet
                {
                    Paths =
                    [
                        "App.xaml.cs",
                        "MainWindow.xaml",
                        "MainWindow.xaml.cs"
                    ],
                    ConflictKeys = ["startup-bootstrap"]
                },
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "preserved-uwp-startup-contract-requires-port",
                    Facts = locations.Select(location =>
                        new MigrationGuidanceFact
                        {
                            Id = $"preserved-startup-reference:{location.Path}",
                            Summary =
                                $"The source startup implementation is preserved at {location.Path}; its launch, activation, and window side effects must be mapped into the target-owned bootstrap.",
                            Locations = [location]
                        }).Append(new MigrationGuidanceFact
                        {
                            Id = "target-startup-ownership",
                            Summary = hasSourceProject
                            ? "The target template owns App.xaml.cs and MainWindow; dependency preparation may proceed independently, while integrated startup verification waits for dependency integration."
                            : "The target template owns App.xaml.cs and MainWindow."
                        }).ToList(),
                    Classification = new MigrationGuidanceClassification
                    {
                        Status = "ambiguous",
                        Summary =
                            "The source startup implementation is authoritative, but each lifecycle side effect needs a target owner before it can be ported safely. Initialization, callback-context and restore checks below are conditional investigations, not detected application defects.",
                        Candidates =
                        [
                            new()
                            {
                                Type = "startup-lifecycle-port",
                                Confidence = "high",
                                Reason =
                                    "App.xaml.cs commonly owns launch, activation, window creation, and startup side effects."
                            }
                        ],
                        DiscriminatingTests =
                        [
                            "Trace source launch and activation handlers to their visible and persistent side effects, including observed source-required cold/warm entry payloads and their consumers.",
                            "Where asynchronous native/browser/control initialization exists, trace actual consumed readiness signals, provider registration callbacks, cancellation and document/editor/window ownership through permanent teardown; distinguish temporary deactivation, unload and picker return from closure.",
                            "If native activation/deactivation/picker/share handlers call non-reentrant services, inspect their synchronous input/COM callback context and service call chains before choosing direct execution or owning-window queue deferral. Reuse existing UWMIG005/UWMIG007/UWMIG016 investigations where present.",
                            "Where persistence/restore exists, compare source serialization and entry selection for valid empty content, missing or legacy sentinel entries, no surviving entries, absent or explicit active entry, and multi-document sessions. Distinguish existing source defects from migration regressions; do not require unrelated application modernization.",
                            "Before real activation replay, follow the selected API's payload ownership/marshaling contract: keep caller-owned activation payloads and the originating COM apartment alive only where that contract requires their continued lifetime. Do not require extra caller/apartment keepalive after a completed copied/serialized handoff that no longer depends on caller-owned objects; launcher acceptance is not target handling, so verify target consumption separately. These API-specific lifetime requirements are a validation prerequisite, not an application repair or evidence that a source baseline passed.",
                            "Launch the target through each observed source-required entry path and verify the first window, page, consumed payload, and startup side effects; record unexercised contracts as unverified."
                        ]
                    },
                    CandidateStrategiesExhaustive = false,
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "port-startup-contract",
                            Summary =
                                "Port source launch and activation behavior into the target-owned desktop bootstrap.",
                            Actions =
                            [
                                "Trace source launch/activation handlers and window creation.",
                                "Integrate required behavior without replacing the WinUI template bootstrap."
                            ],
                            Preconditions =
                            [
                                "The source startup invariant and owning target Window are known."
                            ],
                            Risks =
                            [
                                "Copying the UWP App class can reintroduce Window.Current or invalid lifecycle assumptions."
                            ]
                        },
                        new()
                        {
                            Id = "coordinate-initialization-teardown",
                            Summary =
                                "Coordinate asynchronous initialization and permanent teardown only where those lifetimes exist.",
                            Preconditions =
                            [
                                "The source consumes asynchronous native/browser/control initialization or readiness/provider registration callbacks tied to a document, editor or window."
                            ],
                            Actions =
                            [
                                "Trace actual consumed readiness signals and provider registration callbacks through their callers, awaited completion, cancellation tokens, subscriptions and owning document/editor/window; control creation alone does not establish readiness.",
                                "Establish actual permanent document/window teardown rather than inferring it from deactivation, temporary unload or picker return. Guard late callbacks and cancel/drain appropriate owner-bound work before destroying its HWND, preserving required shutdown ordering.",
                                "Capture and persist source-required document/session state before disposing document/editor owners; coordinate pending initialization and registration so callbacks cannot access disposed owners or revive closed UI. Treat initialization cancellation as intentional teardown cancellation only after actual permanent teardown is established; preserve other errors."
                            ],
                            Risks =
                            [
                                "Fast close during initialization can race readiness/provider callbacks, lose persisted state or access disposed document/editor/native owners."
                            ]
                        },
                        new()
                        {
                            Id = "respect-native-callback-context",
                            Summary =
                                "Defer non-reentrant service work only when the actual native callback context requires it.",
                            Preconditions =
                            [
                                "Actual native activation/deactivation/picker/share handlers call services that are non-reentrant in synchronous input/COM callback contexts."
                            ],
                            Actions =
                            [
                                "Inspect the actual handler context and call chain, including logging session recreation, persistence and browser/native COM; being on the owning UI thread alone does not prove reentrancy is safe.",
                                "Where that context requires deferral, use the owning window's queue and preserve ordering, awaited completion and errors. Handle enqueue rejection and closing/closed-owner guards both before scheduling and when the callback runs; do not turn required work into unobserved fire-and-forget.",
                                "Reuse existing UWMIG005 dispatch, UWMIG007 window ownership and UWMIG016 picker investigations where present, connecting picker cancellation/reactivation to the same lifecycle owner rather than creating duplicate TODOs."
                            ],
                            Risks =
                            [
                                "Blind deferral can reorder required side effects, lose completion/errors or execute after the owner has closed; not all Activated callbacks or COM calls require deferral."
                            ]
                        },
                        new()
                        {
                            Id = "preserve-session-restore-contract",
                            Summary =
                                "Preserve source-required persistence and restore semantics where that contract exists.",
                            Preconditions =
                            [
                                "A source persistence/restore contract exists and its serialization, document ownership and active-entry selection behavior have been compared with the target."
                            ],
                            Actions =
                            [
                                "Distinguish valid empty document content from missing entries and legacy sentinel entries using the source format and behavior; do not use content emptiness alone to decide whether an entry survives.",
                                "Trace restore with no surviving entries, an absent active entry, an explicit active entry including one that does not survive restore, and multi-document sessions; preserve source-required document ordering, active selection and fallback behavior.",
                                "Compare normal save/close/restart and meaningful restore boundaries with source behavior. Record existing source defects separately from migration regressions instead of demanding arbitrary application modernization."
                            ],
                            Risks =
                            [
                                "Filtering valid empty documents or assuming an active/surviving entry exists can silently lose content, restore the wrong document or fail on an empty session."
                            ]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not overwrite the WinUI App.xaml.cs or MainWindow bootstrap with the preserved UWP file.",
                        "Do not drop source startup side effects because the target launches.",
                        "Do not treat a successful build/startup or catching errors as proof that activation payloads, window ownership or source-required lifecycle behavior are preserved.",
                        "Do not prescribe Task.Yield as a universal readiness or reentrancy fix, swallow arbitrary initialization/native callback exceptions, or label initialization cancellation intentional teardown without established permanent teardown.",
                        "Do not equate temporary deactivation, unload or picker cancellation with permanent document/window teardown, or dispose document/editor owners before preserving source-required state.",
                        "Do not require all Activated callbacks or all COM calls to be deferred; inspect the actual callback context, consumed services and ownership contract.",
                        "Do not discard valid empty content as missing/legacy sentinel data, assume a surviving active entry, or impose unrelated persistence modernization.",
                        "Do not treat launcher acceptance as target handling or an invalid activation harness as proof of an application defect or a passing source baseline."
                    ],
                    CompletionConditions =
                    [
                        "Every source startup or activation side effect has an explicit target owner.",
                        "The actual inventoried startup surface passes with the intended initial window, content, and startup side effects.",
                        "Observed source-required cold/warm entry payloads are consumed by the intended target handlers with equivalent ownership, ordering and side effects; real activation replay maintains caller-owned payload/apartment lifetimes only where required by the selected API's payload ownership/marshaling contract.",
                        "Where asynchronous initialization exists, fast close during initialization verifies readiness/provider callbacks and intentional teardown cancellation without disposed-owner access, with required state preserved before document/editor disposal and appropriate work cancelled/drained before HWND destruction.",
                        "Where a native picker contract exists, verify picker cancellation/reactivation. Where native activation/deactivation/picker/share callback contracts exist, verify required side effects and non-reentrant service execution, ordering, completion/errors, enqueue rejection and close guards as applicable.",
                        "Where persistence/restore exists, verify normal save/close/restart and meaningful restore boundaries: valid empty content versus missing/legacy sentinel entries, no surviving entries, absent/explicit active entry and multi-document sessions, against the source-required contract with existing source defects distinguished from migration regressions.",
                        "Record specialized or human lifecycle evidence separately from UIA structure and leave unexercised contracts explicitly unverified; successful build/startup or caught errors alone is insufficient."
                    ],
                    CompletionChecks =
                    [
                        new()
                        {
                            Id = "startup-replay-passed",
                            Summary =
                                "Bind the actual inventoried startup surface that exposes the target startup invariant.",
                            VerificationKind = "surface-binding",
                            Target = "UWMIG004",
                            Expected = "passed",
                            AssertionIds = ["target-reachable", "uia-structure-match"]
                        },
                        new()
                        {
                            Id = "source-startup-contract-review",
                            Summary = "Review source-required launch/activation payloads, ownership, ordering and side effects, plus initialization/teardown, native callback context and persistence/restore where those contracts exist, separately from UIA structure. Real activation replay follows the selected API's payload ownership/marshaling contract, keeping caller-owned payloads and the originating COM apartment alive only where required by that contract; launcher acceptance alone is insufficient.",
                            VerificationKind = "todo-resolution-evidence", Target = "UWMIG004", Expected = "terminal-with-evidence"
                        }
                    ]
                }
            };
        }

        private static List<MigrationLocation> PreservedAppLocations(
            IReadOnlyList<string> preservedStartup,
            Func<string, bool> predicate) =>
            preservedStartup.Where(predicate)
                .Select(path => new MigrationLocation
                {
                    Path = NormalizePath(Path.Combine(
                        ".uwp-source",
                        path + ".reference"))
                })
                .ToList();

        private static MigrationTodo CreateProjectDependenciesTodo(
            string sourceRoot,
            string targetRoot,
            IReadOnlyList<string> sourceFiles,
            IReadOnlyList<string> sourceProjects,
            MigrationDependencyAnalysis dependencyAnalysis)
        {
            var locations = sourceProjects.Select(path => new MigrationLocation
            {
                Path = NormalizePath(Path.Combine(
                    ".uwp-source",
                    Path.GetFileName(path) + ".reference"))
            }).ToList();
            var facts = new List<MigrationGuidanceFact>();
            IReadOnlyList<string> browserAssociatedTypes = [];
            foreach (var (package, index) in dependencyAnalysis.PackageReferences
                .OrderBy(package => package.SourceProject, StringComparer.Ordinal)
                .ThenBy(package => package.Id, StringComparer.Ordinal)
                .ThenBy(package => package.Version, StringComparer.Ordinal)
                .Select((package, index) => (package, index)))
            {
                facts.Add(new MigrationGuidanceFact
                {
                    Id = $"package-reference:{index}",
                    Summary =
                        $"Package '{package.Id}' version '{package.Version ?? "<unspecified>"}' is declared by '{package.SourceProject}' with resolution '{package.ResolutionStatus}' and compatibility '{package.CompatibilityStatus}'"
                        + (string.IsNullOrWhiteSpace(package.Condition)
                            ? "."
                            : $" under condition '{package.Condition}'."),
                    Locations = DependencyDeclarationLocations(
                        sourceRoot, targetRoot, package.SourceProject, package.Line)
                });
            }
            foreach (var (projectReference, index) in dependencyAnalysis.ProjectReferences
                .OrderBy(reference => reference.SourceProject, StringComparer.Ordinal)
                .ThenBy(reference => reference.Include, StringComparer.Ordinal)
                .Select((reference, index) => (reference, index)))
            {
                facts.Add(new MigrationGuidanceFact
                {
                    Id = $"project-reference:{index}",
                    Summary =
                        $"Project reference '{projectReference.Include}' from '{projectReference.SourceProject}' resolves as '{projectReference.ResolvedPath ?? "<unresolved>"}' with resolution '{projectReference.ResolutionStatus}', compatibility '{projectReference.CompatibilityStatus}', and outsideSourceRoot={projectReference.OutsideSourceRoot.ToString().ToLowerInvariant()}.",
                    Locations = DependencyDeclarationLocations(
                        sourceRoot, targetRoot, projectReference.SourceProject, projectReference.Line)
                });
            }
            foreach (var (issue, index) in dependencyAnalysis.Issues
                .OrderBy(issue => issue.SourceProject, StringComparer.Ordinal)
                .ThenBy(issue => issue.Kind, StringComparer.Ordinal)
                .Select((issue, index) => (issue, index)))
            {
                facts.Add(new MigrationGuidanceFact
                {
                    Id = $"dependency-inspection-issue:{index}",
                    Summary =
                        $"Dependency inspection issue '{issue.Kind}' affects '{issue.SourceProject}': {issue.Reason}",
                    Locations = DependencyDeclarationLocations(
                        sourceRoot, targetRoot, issue.SourceProject, null)
                });
            }
            if (facts.Count == 0)
            {
                facts.Add(new MigrationGuidanceFact
                {
                    Id = "source-project-inventory",
                    Summary =
                        $"Dependency analysis inspected {dependencyAnalysis.Projects.Count} source project(s) and found no package/project references or inspection issues.",
                    Locations = locations
                });
            }
            if (dependencyAnalysis.PackageReferences.Count > 0
                || dependencyAnalysis.ProjectReferences.Count > 0)
            {
                var consumers = CreateDependencyConsumerFacts(sourceRoot, targetRoot, sourceFiles);
                facts.AddRange(consumers.Facts);
                browserAssociatedTypes = consumers.BrowserAssociatedTypes;
            }
            var todo = new MigrationTodo
            {
                Id = "UWMIG003",
                Category = "project-dependencies",
                Priority = "required",
                Summary =
                    "Review UWP project references, linked content, and dependencies",
                Reason =
                    "Use dependencyAnalysis for the source project-reference graph. Project/package references and files linked from outside the source root require an explicit target-compatibility decision before they can be migrated safely.",
                Locations = locations,
                AffectedStates = ["target-build"],
                AffectedFeatures =
                [
                    "dependency-contracts",
                    "project-graph"
                ],
                TouchSet = new MigrationTodoTouchSet
                {
                    Paths =
                    [
                        "*.csproj",
                        "Directory.Packages.props",
                        "Directory.Build.props"
                    ],
                    ProjectItems =
                    [
                        "PackageReference",
                        "ProjectReference",
                        "Content",
                        "PRIResource"
                    ],
                    ConflictKeys =
                    [
                        "dependency-contract",
                        "target-project-graph"
                    ]
                },
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "source-dependency-contract-requires-decision",
                    Facts = facts,
                    Classification = new MigrationGuidanceClassification
                    {
                        Status = dependencyAnalysis.Issues.Count == 0
                            ? "provisional"
                            : "ambiguous",
                        Summary =
                            "Dependency declarations are authoritative; target compatibility remains provisional until the consumed API contract is compared.",
                        Candidates =
                        [
                            new()
                            {
                                Type = "target-compatible-dependency",
                                Confidence = "medium",
                                Reason =
                                    "A source package or project may have a WinUI-compatible release with a compatible consumed contract."
                            },
                            new()
                            {
                                Type = "target-owned-adapter-or-port",
                                Confidence = "medium",
                                Reason =
                                    "Contract differences may require an adapter, source port, or equivalent target implementation."
                            }
                        ],
                        DiscriminatingTests =
                        [
                            "Inventory the exact source dependency members consumed by reachable application code.",
                            "Build and replay the dependent feature against the selected target contract."
                        ]
                    },
                    CandidateStrategiesExhaustive = false,
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "use-compatible-target-dependency",
                            Summary =
                                "Use a target-compatible package or project only when its consumed contract is compatible.",
                            Actions =
                            [
                                "Start at the dependency-consumer facts and preserved source declarations. They are bounded syntax hints, not package/type binding or reachability proof; inspect omitted uses and unresolved receivers as well.",
                                "Compare actual consumed properties, binding direction, events, awaited results, synchronous cancellation, ownership and teardown before choosing a compatible release.",
                                "Reference the compatible target dependency and verify each affected feature."
                            ],
                            Preconditions =
                            [
                                "A maintained target-compatible dependency exists.",
                                "Its consumed contract is proven compatible."
                            ],
                            Risks =
                            [
                                "Matching package names or type shapes can hide semantic incompatibilities."
                            ]
                        },
                        new()
                        {
                            Id = "create-target-owned-compatibility-boundary",
                            Summary =
                                "Use a target-owned adapter, maintainable source port, or equivalent implementation for an incompatible contract.",
                            Actions =
                            [
                                "Follow dependencyAnalysis project references to port leaf libraries before integrating their consumers. Keep the target graph contained; do not activate the source UWP projects unchanged.",
                                "Use the cited C# construction/member locations, XAML attributes and callbacks to write down the minimum consumed contract: two-way updates, provider registration, synchronous results/cancellation, errors and owner lifetime where present.",
                                "Compile the target-owned libraries, then integrate and exercise each affected feature. Library compilation is an intermediate checkpoint, not evidence that bindings, callbacks or runtime assets work."
                            ],
                            Preconditions =
                            [
                                "The consumed source contract and target ownership boundary are known."
                            ],
                            Risks =
                            [
                                "Type-shaped shims can compile while dropping events, state changes, errors, or lifetime behavior."
                            ]
                        },
                        new()
                        {
                            Id = "port-browser-backed-control",
                            Summary = "Preserve a browser-backed control's consumed contract when a compatible target implementation is unavailable.",
                            Preconditions = ["Source inspection confirms a browser-backed control and identifies its actual app-facing consumers; this route is not required for unrelated dependencies."],
                            Actions =
                            [
                                "Preserve the real runtime assets and resolve their packaged/deployed paths from the selected project's fresh build output. Confirm the deployed files match that output, not leftovers from an earlier deployment. For WinUI WebView2, await EnsureCoreWebView2Async on the owning UI thread before configuring navigation or messaging; do not block that thread with Result or Wait. See https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/webview2.",
                                "Trace source-to-control and control-to-source text/state changes, provider registration, completion/hover callbacks, and error propagation where consumed. Preserve ordering, awaited results and loop prevention rather than implementing only matching type signatures.",
                                "If JavaScript interop is needed, distinguish the selected .NET and WinRT projection routes; do not assume their host-object APIs are interchangeable. See https://learn.microsoft.com/en-us/microsoft-edge/webview2/how-to/winrt-from-js. An asynchronous message round trip cannot directly implement a source callback that synchronously returns Handled or a cancellation result.",
                                "For .NET objects exposed as raw IDispatch hosts, test named-member lookup and invocation from the real page under the selected .NET and WebView2 runtime. ComVisible, DispId and successful AddHostObjectToScript registration do not establish GetTypeInfo/GetIDsOfNames/Invoke compatibility. Prefer a supported projection or a bridge exercised in that target environment; a callable default member using DISPID_VALUE (0) requires matching managed and JavaScript contracts and is not a universal COM fix.",
                                "For consumed synchronous callbacks, preserve the combined Handled/cancellation result instead of overwriting an earlier handler's decision. Do not re-enter WebView2, synchronously wait for script, or perform work requiring nested native message processing before the host callback returns; queue that work on the owning UI dispatcher.",
                                "Scope initialization and event subscriptions to the live control/document. Detach handlers and reject stale callbacks on close/replacement; exercise edit-to-preview, reverse updates, callbacks, and close/reopen without duplicate events or an endless loading state. Drive real keyboard/editor input through the page into the managed consumer and check callback results and browser default actions, not only initialization."
                            ],
                            Risks = ["A navigated WebView or a registered host object can still fail named-member discovery on first input; a visible editor shell does not prove bidirectional state, callbacks, default actions, deployed assets or correct teardown."]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not delete a dependency or linked item solely to obtain a clean build.",
                        "Do not substitute a similarly named package without comparing the consumed contract.",
                        "Do not keep target project references to source-checkout or machine-specific paths.",
                        "Do not replace a real dependency with an empty feature, no-op implementation or type-shaped shim.",
                        "Do not silently replace synchronous cancellation or return semantics with fire-and-forget asynchronous messages.",
                        "Do not treat ComVisible/IDispatch declarations, successful AddHostObjectToScript registration, or a WebView ready event as proof that JavaScript can invoke the bridge.",
                        "Do not swallow a bridge error, return fabricated success, or remove a consumed callback merely to keep the application running."
                    ],
                    CompletionConditions =
                    [
                        "Every source package and project reference has a recorded target compatibility decision.",
                        "Every consumed dependency contract is implemented by the selected target dependency, adapter, port, or equivalent.",
                        "Exercise affected binding directions, awaited results, callbacks, errors and close/reopen lifetimes against the source contract. Build success and UIA reachability alone do not prove these behaviors; record untested behavior explicitly.",
                        "For browser-backed ports, record real-page input reaching the managed consumer, synchronous handled/cancellation results and browser default actions where consumed, and evidence that deployed runtime assets match the selected fresh build output. Behavior not exercised remains an explicit unverified handoff.",
                        "The target project graph is contained and the analyzer-enabled build succeeds."
                    ],
                    CompletionChecks =
                    [
                        new()
                        {
                            Id = "dependency-contract-review",
                            Summary =
                                "Review the target implementation of each consumed source dependency contract.",
                            VerificationKind = "dependency-contract-review",
                            Target = "dependencyAnalysis",
                            Expected =
                                "The selected target dependency, adapter, or port preserves consumed members, events, errors, and ownership behavior; source declarations remain unchanged. For browser-backed ports, review real-page bridge invocation, handled/default-action results and fresh build/deployment asset provenance; explicitly hand off behavior not exercised."
                        },
                        new()
                        {
                            Id = "target-project-graph-contained",
                            Summary =
                                "The target project graph has no incomplete ownership or portability issue.",
                            VerificationKind = "report-field",
                            Target = "mechanicalVerification.targetProjectGraph.status",
                            Expected = "passed"
                        },
                        new()
                        {
                            Id = "target-build-passed",
                            Summary =
                                "The analyzer-enabled target build succeeds after dependency decisions.",
                            VerificationKind = "build-attestation",
                            Target = "target-build",
                            Expected = "passed"
                        }
                    ]
                }
            };
            var guidance = todo.Guidance!;
            guidance.Classification!.DiscriminatingTests.Add(
                "If backing is unknown, inspect the implementation and runtime assets associated with the cited dependency consumer before choosing a native or browser-specific port. A package/control name, or an unrelated WebView elsewhere in the application, does not establish browser backing.");
            if (browserAssociatedTypes.Count == 0)
            {
                guidance.CandidateStrategies.RemoveAll(strategy => strategy.Id == "port-browser-backed-control");
                guidance.ForbiddenShortcuts.RemoveAll(shortcut =>
                    shortcut.Contains("ComVisible/IDispatch", StringComparison.Ordinal)
                    || shortcut.Contains("bridge error", StringComparison.Ordinal));
                guidance.CompletionConditions.RemoveAll(condition => condition.StartsWith("For browser-backed ports,", StringComparison.Ordinal));
                guidance.CompletionChecks.Single(check => check.Id == "dependency-contract-review").Expected =
                    "The selected target dependency, adapter, or port preserves consumed members, events, errors, and ownership behavior; source declarations remain unchanged. Explicitly hand off behavior not exercised.";
            }
            else
            {
                guidance.CandidateStrategies.Single(strategy => strategy.Id == "port-browser-backed-control").Preconditions.Insert(0,
                    $"Associated browser API syntax was found for [{string.Join("; ", browserAssociatedTypes)}]; confirm these consumers' implementation and asset ownership before selecting this route.");
            }
            return todo;
        }

        private static MigrationTodo CreateManifestTodo(
            string targetRoot,
            IReadOnlyList<string> manifests,
            List<string> activationCategories,
            MigrationActivationAnalysis activationAnalysis)
        {
            var locations = manifests.Select(path => new MigrationLocation
            {
                Path = NormalizePath(Path.GetRelativePath(targetRoot, path))
            }).ToList();
            var features = activationCategories.Count == 0
                ? ["manifest-capabilities"]
                : activationCategories
                    .Select(category => $"activation:{category}")
                    .Prepend("manifest-capabilities")
                    .ToList();
            var affectedStates = activationCategories.Count == 0
                ? ["app-launch"]
                : activationCategories
                    .Select(category => $"activation:{category}")
                    .ToList();
            return new MigrationTodo
            {
                Id = "UWMIG002",
                Category = "manifest",
                Priority = "required",
                Summary =
                    "Review UWP manifest capabilities and extensions for WinUI 3 desktop",
                Reason =
                    "Safe activation declarations may be migrated mechanically, but application lifecycle routing and runtime activation behavior still require semantic implementation and validation.",
                Locations = locations,
                AffectedStates = affectedStates,
                AffectedFeatures = features,
                TouchSet = new MigrationTodoTouchSet
                {
                    Paths =
                    [
                        "Package.appxmanifest",
                        "App.xaml.cs"
                    ],
                    ConflictKeys =
                    [
                        "activation-routing",
                        "startup-bootstrap"
                    ]
                },
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "manifest-contract-requires-desktop-review",
                    Facts = new List<MigrationGuidanceFact>
                    {
                        new()
                        {
                            Id = "preserved-source-manifest",
                            Summary =
                                $"The UWP manifest was preserved for review at {string.Join(", ", locations.Select(location => location.Path))}.",
                            Locations = locations
                        },
                        new()
                        {
                            Id = "activation-contract-analysis",
                            Summary =
                                $"Activation analysis found {activationAnalysis.Contracts.Count} contract(s), {activationAnalysis.Issues.Count} issue(s), and status '{activationAnalysis.Status}'.",
                            Locations = locations
                        }
                    }.Concat(activationAnalysis.Contracts
                        .OrderBy(contract => contract.Id, StringComparer.Ordinal)
                        .Select((contract, index) => new MigrationGuidanceFact
                        {
                            Id = activationAnalysis.Contracts.Count(candidate => candidate.Id == contract.Id) > 1
                                ? $"activation-contract:{contract.Id}:{index}" : $"activation-contract:{contract.Id}",
                            Summary =
                                $"Activation contract '{contract.Id}' category '{contract.Category}' uses source schema '{contract.SourceSchema}', migration status '{contract.MigrationStatus}', target schema '{contract.TargetSchema ?? "<none>"}', and verification status '{contract.VerificationStatus}'.",
                            Locations = [new() { Path = SourceProjectEvidencePath(contract.SourceLocation.Path), Line = contract.SourceLocation.Line }]
                        }))
                        .Concat(activationAnalysis.Issues
                            .OrderBy(issue => issue.Kind, StringComparer.Ordinal)
                            .Select((issue, index) => new MigrationGuidanceFact
                            {
                                Id = $"activation-inspection-issue:{index}",
                                Summary =
                                    $"Activation inspection issue '{issue.Kind}' with severity '{issue.Severity}': {issue.Reason}",
                                Locations = issue.Location is null
                                    ? [.. locations]
                                    : [issue.Location]
                            }))
                        .ToList(),
                    Classification = new MigrationGuidanceClassification
                    {
                        Status = activationAnalysis.Issues.Count == 0
                            ? "confirmed"
                            : "ambiguous",
                        Summary =
                            "Manifest declarations are confirmed source facts; desktop declaration support and lifecycle routing require separate validation.",
                        Candidates =
                        [
                            new()
                            {
                                Type = "mechanically-migrated-declaration",
                                Confidence = activationAnalysis.Status == "passed"
                                    ? "high"
                                    : "medium",
                                Reason =
                                    "Supported protocol and file-association declarations may already be present in the target manifest."
                            },
                            new()
                            {
                                Type = "semantic-activation-routing",
                                Confidence = "high",
                                Reason =
                                    "Runtime activation routing remains application-owned even when the declaration migrates mechanically."
                            }
                        ],
                        DiscriminatingTests =
                        [
                            "Compare each source capability/extension with the target manifest declaration and desktop support contract.",
                            "Invoke every declared activation category and verify target routing, payload handling, and visible state."
                        ]
                    },
                    CandidateStrategiesExhaustive = false,
                    MechanicallyAppliedTransforms =
                    [
                        new()
                        {
                            Id = "UWMIG-ACTIVATION-MANIFEST",
                            Summary =
                                "Supported deterministic activation declarations were migrated before semantic review."
                        }
                    ],
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "retain-supported-desktop-declaration",
                            Summary =
                                "Retain the mechanically migrated declaration when Windows App SDK desktop support and source semantics match.",
                            Actions =
                            [
                                "Verify the target manifest schema and declaration payload.",
                                "Connect the activation callback to the target-owned startup/window routing path."
                            ],
                            Preconditions =
                            [
                                "The declaration category is supported for the selected deployment model.",
                                "The source activation payload contract is known."
                            ],
                            Risks =
                            [
                                "A valid declaration without runtime routing can launch the app but lose the activation payload."
                            ]
                        },
                        new()
                        {
                            Id = "implement-desktop-equivalent-contract",
                            Summary =
                                "Use an explicit desktop capability, registration, or application-owned equivalent when the UWP declaration is not directly portable.",
                            Actions =
                            [
                                "Identify the desktop authority and lifecycle contract for the feature.",
                                "Implement registration and runtime handling in the target solution."
                            ],
                            Preconditions =
                            [
                                "Authoritative platform evidence identifies the required desktop contract."
                            ],
                            Risks =
                            [
                                "Inventing manifest namespaces or interop contracts can create declarations that package but never work."
                            ]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not copy the UWP manifest over the WinUI package manifest.",
                        "Do not invent unsupported manifest namespaces or interop interfaces.",
                        "Do not mark activation complete after declaration migration without replaying the activation payload."
                    ],
                    CompletionConditions =
                    [
                        "Every source capability and extension has a target declaration, explicit equivalent, or evidence-backed exclusion.",
                        "Every activation category routes its payload to the intended target state.",
                        "Target manifest verification and activation replay pass."
                    ],
                    CompletionChecks =
                    [
                        new()
                        {
                            Id = "activation-contract-review",
                            Summary =
                                "Review desktop declarations and activation routing against the source contracts.",
                            VerificationKind = "activation-contract-review",
                            Target = "activationAnalysis",
                            Expected =
                                "Every source capability and extension has a target declaration, explicit equivalent, or evidence-backed exclusion; each activation category delivers its payload to the intended destination with the source repeat-activation and error behavior."
                        },
                        new()
                        {
                            Id = "target-build-passed",
                            Summary =
                                "The analyzer-enabled target build succeeds after manifest migration.",
                            VerificationKind = "build-attestation",
                            Target = "target-build",
                            Expected = "passed"
                        }
                    ]
                }
            };
        }

        private static MigrationTodo CreateDispatcherResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG005",
                Category = "dispatcher",
                Priority = "required",
                Summary = "Review remaining Dispatcher and CoreDispatcher operations",
                Reason = "Only this/unqualified DependencyObject.Dispatcher.HasThreadAccess in proven Page code-behind is converted. Other receiver identities, partial/inherited members and RunAsync completion require code-specific review; an application-owned dispatcher may need no change.",
                Locations = locations,
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "dispatcher-operation-requires-semantic-port",
                    Classification = ProvisionalClassification("Receiver identity and callback/thread behavior require source-specific proof.", "uwp-dispatcher-operation", "application-owned-dispatcher"),
                    Facts = [new() { Id = "dispatcher-residual-detected", Summary = "Dispatcher-like syntax remains; no callback scheduling or completion semantics were changed.", Locations = locations }],
                    MechanicallyAppliedTransforms = [new() { Id = "UWMIG-DISPATCHER", Summary = "Only a proven Page's this/unqualified inherited HasThreadAccess receiver is converted." }],
                    CandidateStrategies =
                [
                    new()
                    {
                        Id = "use-dispatcher-queue", Summary = "Use the relevant WinUI object's DispatcherQueue for a confirmed UWP dispatcher operation.",
                        Actions = ["Resolve the operation's owning UI object.", "Preserve await completion, ordering, priority intent, exceptions and enqueue rejection; TryEnqueue alone is not equivalent to an awaited RunAsync."],
                        Preconditions = ["The receiver is the UWP dispatcher and the owning WinUI object is known."],
                        Risks = ["Fire-and-forget callbacks hide errors or change completion ordering."]
                    },
                    new()
                    {
                        Id = "remove-unnecessary-dispatch", Summary = "Invoke directly only after proving every caller is already on the owning UI thread.",
                        Actions = ["Trace every caller and preserve asynchronous completion."],
                        Preconditions = ["Every caller is proven to run on the owning UI thread."],
                        Risks = ["Removing necessary dispatch introduces cross-thread access."]
                    }
                ],
                    ForbiddenShortcuts = ["Do not replace asynchronous dispatch with an unobserved fire-and-forget task.", "Do not use an unrelated window or control's DispatcherQueue.", "Do not change an application-owned dispatcher simply because its name matches."],
                    CompletionConditions = ["Resolve each receiver's actual type.", "For confirmed UWP operations verify owning-thread execution, completion ordering, enqueue rejection and exception behavior; record specialized or human evidence separately from UIA structure."]
                }
            };

        private static MigrationTodo CreateWindowingResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG007",
                Category = "windowing",
                Priority = "required",
                Summary = "Replace confirmed platform Window.Current with an explicit owner",
                Reason = "The correct replacement depends on the operation's window, lifetime and coordinate contract, not on a process-wide active-window guess.",
                Locations = locations,
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "window-current-requires-explicit-owner",
                    Facts = [new() { Id = "window-current-residual-detected", Summary = "Target source contains a confirmed platform Window.Current receiver.", Locations = locations }],
                    CandidateStrategies =
                [
                    new() { Id = "pass-owning-window", Summary = "Carry the owning Window through the existing composition boundary.", Preconditions = ["The affected UI flow's owner is known."], Actions = ["Pass the live owner without imposing a new navigation/MVVM architecture."], Risks = ["A cached stale Window retains closed UI or routes work to the wrong window."] },
                    new() { Id = "use-app-window-or-xaml-root", Summary = "Choose the narrower AppWindow, HWND or XamlRoot contract only when it matches intent.", Preconditions = ["The operation's required behavior is defined."], Actions = ["Resolve the narrower contract from the actual owner."], Risks = ["These contracts are not interchangeable."] }
                ],
                    ForbiddenShortcuts = ["Do not introduce a process-wide Window singleton unless the application is proven to be permanently single-window.", "Do not select an arbitrary active window when ownership is ambiguous."],
                    CompletionConditions = ["No incompatible platform Window.Current remains.", "Every affected path uses its actual live owner and preserves lifecycle behavior."]
                }
            };

        private static MigrationTodo CreateWindowSizingResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG008",
                Category = "window-sizing",
                Priority = "required",
                Summary = "Resolve the intended Window.Current.Bounds coordinate contract",
                Reason = "For XAML layout, use the owning loaded element's XamlRoot.Size after readiness; initial window bounds may be zero. For physical/window management coordinates choose an appropriate owner-based AppWindow/Win32 contract and preserve units, DPI and update timing.",
                Locations = locations
            };

        private static MigrationTodo CreateDisplayInformationResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG009",
                Category = "display-information",
                Priority = "required",
                Summary = "Resolve the display API identity, SDK/profile and intended property",
                Reason = "First prove the receiver's type and selected Windows App SDK/Windows SDK version and packaged/unpackaged profile. For confirmed Windows.Graphics.Display.DisplayInformation.GetForCurrentView, distinguish XAML rasterization scale from monitor orientation and other display properties. XamlRoot.RasterizationScale may fit XAML DPI; API-specific HWND interop or monitor APIs may fit other contracts. Preserve ownership, update events, units and multi-monitor behavior; no universal interop prohibition or Win32 route is prescribed.",
                Locations = locations,
                Guidance = new()
                {
                    ReasonCode = "display-api-identity-and-profile-review",
                    Facts = [new()
                    {
                        Id = "display-call-residual-detected",
                        Summary = "GetForCurrentView-like syntax remains at these locations; receiver identity, consumed display properties and owning UI have not been established.",
                        Authority = "provisional-detection",
                        Locations = locations
                    }],
                    Classification = ProvisionalClassification("Name spelling does not establish a platform receiver or a particular interop route.", "platform-display-information", "application-owned-display-contract"),
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "use-owning-xaml-scale",
                            Summary = "Use the consuming XAML element's scale for a confirmed XAML rasterization contract.",
                            Preconditions = ["The receiver is Windows.Graphics.Display.DisplayInformation and RawPixelsPerViewPixel is consumed as the owning XAML element's DIP-to-physical-pixel scale."],
                            Actions =
                            [
                                "Read the consuming element's XamlRoot.RasterizationScale on its UI thread after it is attached and loaded; XamlRoot can be null in a constructor. For capture, also wait for nonzero arranged ActualWidth/ActualHeight and preserve the source's readiness/error behavior.",
                                "If scale feeds RenderTargetBitmap, trace ActualWidth/ActualHeight through the selected RenderAsync overload and preserve the source's rounding and single DIP-to-pixel conversion; do not apply scale twice or silently substitute native rendering dimensions.",
                                "Await RenderAsync before GetPixelsAsync. Pass the actual bitmap.PixelWidth and bitmap.PixelHeight to BitmapEncoder, not assumed request dimensions: texture limits can shrink the result. Preserve the source's pixel format, alpha mode, DPI metadata, asynchronous errors and real file output.",
                                "Re-read the live owner's scale for each capture. If the source reacts to DPI changes, preserve that behavior through XamlRoot.Changed and detach handlers when the owner changes or ends."
                            ],
                            Risks = ["A stale or unready XamlRoot selects the wrong scale; double scaling or encoding requested rather than actual pixel dimensions corrupts capture output."]
                        },
                        new()
                        {
                            Id = "use-window-owned-display-contract",
                            Summary = "Resolve a window or monitor display API for properties that XAML scale does not represent.",
                            Preconditions = ["The receiver is Windows.Graphics.Display.DisplayInformation, and the source consumes display properties or events beyond XAML rasterization scale."],
                            Actions =
                            [
                                "Inventory consumed properties and events, then check their support in the selected SDK/profile. Where supported, Microsoft.Graphics.Display.DisplayInformation.CreateForWindowId uses the actual top-level WindowId and requires a thread with a running DispatcherQueue; otherwise resolve documented API-specific interop or monitor APIs.",
                                "Preserve the actual owner's monitor selection, property units, change notifications and subscription lifetime; XamlRoot.RasterizationScale alone does not replace orientation, color-profile or other display contracts."
                            ],
                            Risks = ["A similarly named API may omit consumed properties or change event semantics; an arbitrary active window can select a different monitor."]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not change an application-owned API or assert that a versioned interop interface is universally unavailable.",
                        "Do not substitute fixed DPI, scale 1 or an unrelated process-wide window for the source's live owning-element scale.",
                        "Do not report successful capture from UI text alone, hard-code pixel dimensions, or hide rendering/encoding failures."
                    ],
                    CompletionConditions =
                    [
                        "Resolve original and target type identity, selected SDK/profile, owner, units and update events; record source-specific semantic evidence.",
                        "For XAML capture consumers, check the actual saved image's dimensions and content at non-100% scale and after relevant DPI/monitor changes; preserve source rounding, readiness, encoding and failure behavior. UIA reachability alone does not verify image pixels."
                    ]
                }
            };

        private static MigrationTodo CreateXamlItemsPanelTodo(
            List<MigrationLocation> locations,
            List<MigrationGuidanceFact> facts) => new()
            {
                Id = "UWMIG010",
                Category = "xaml-items-panel",
                Priority = "required",
                Summary = "Replace remaining VirtualizingStackPanel elements with a WinUI-compatible items panel",
                Reason = "Only a sole, empty VirtualizingStackPanel child of ItemsPanelTemplate with attributes known to be supported by ItemsStackPanel is converted automatically. Review other contexts and translate VirtualizingStackPanel-specific properties or attached virtualization settings before replacing the element.",
                Locations = locations
                .DistinctBy(location => (location.Path, location.Line))
                .ToList(),
                Guidance = new()
                {
                    ReasonCode = "items-panel-context-requires-review",
                    Facts = facts,
                    Classification = ProvisionalClassification(
                        "Panel spelling and static resource context are detection hints, not proof of platform identity or the effective owning ItemsControl.",
                        "platform-items-panel", "application-owned-panel"),
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "port-platform-items-panel",
                            Summary = "Select a supported panel for the actual platform ItemsControl and translate its consumed settings.",
                            Preconditions = ["The panel is a platform type and its effective ItemsControl, ItemsPanelTemplate and style scope are known."],
                            Actions =
                            [
                                "Start at each fact's rejection reason, template key and cited style files. Follow ItemsPanel/StaticResource references to the actual owning control; a resource-key match alone does not prove effective resource lookup.",
                                "Use ItemsStackPanel only where the selected WinUI control supports it. Translate each cited unsupported attribute, attached setting and type-targeted style rather than copying legacy settings unchanged.",
                                "Preserve orientation, grouping, scrolling, realization/virtualization and item-container behavior; exercise enough items to observe scrolling and realization, not just the first visible items."
                            ],
                            Risks = ["A panel that builds can still lose virtualization, style application or the owning control's item behavior."]
                        },
                        new()
                        {
                            Id = "preserve-nonstandard-panel-contract",
                            Summary = "Port non-template layout or custom panel behavior through a target-owned layout implementation.",
                            Preconditions = ["The cited nonstandard parent, multiple children, child content or custom settings are required by the source."],
                            Actions = ["Inspect the cited parent and source layout behavior, then choose a supported layout/panel without dropping children or replacing the consuming control to silence the TODO."],
                            Risks = ["A name-only replacement can discard layout children or change measurement, scrolling and ownership."]
                        },
                        new()
                        {
                            Id = "retain-application-owned-panel",
                            Summary = "Keep an application-owned type when its target contract remains valid.",
                            Preconditions = ["The namespace/type is proven application-owned rather than the platform VirtualizingStackPanel."],
                            Actions = ["Inspect that implementation and its consumers; record a no-change decision only with actual target compatibility evidence."],
                            Risks = ["A matching short name is not a platform binding or a reason to rewrite business controls."]
                        }
                    ],
                    ForbiddenShortcuts = ["Do not globally replace panel names, drop unsupported attributes/children, or erase styles just to clear the TODO.", "Do not interpret a syntactic implicit-style match as proof that the style is effective at every panel."],
                    CompletionConditions = ["Every residual has a type/context decision; required layout, styles, scrolling and virtualization behavior are preserved.", "Report untested realization, grouping or input behavior separately; build and UIA reachability alone do not prove it."]
                }
            };

        private static MigrationTodo CreateLegacyNamespaceResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG011",
                Category = "legacy-xaml-namespace",
                Priority = "required",
                Summary = "Resolve Windows.UI.Xaml references left after the mechanical namespace pass",
                Reason = "The namespace transform promises that no unexplained Windows.UI.Xaml references remain in inspectable target text.",
                Locations = locations
            };

        private static MigrationTodo CreateProjectItemsTodo(
            ProjectItemMigrationResult projectItems)
        {
            var unresolved = projectItems.UnresolvedItems.ToHashSet(MigrationLocationComparer.Instance);
            var facts = projectItems.DecisionRequiredItems
                .Where(item => unresolved.Contains(item.SourceLocation))
                .Select(item => new MigrationGuidanceFact
                {
                    Id = $"project-item:{item.Id}",
                    Summary = $"Item '{item.Id}' in '{item.SourceProject}': {item.ItemType} {item.ItemOperation}='{item.Include}'; "
                        + $"reason='{item.ReviewReason}'; expected target='{item.ExpectedTargetPath ?? "<unresolved>"}'; link='{item.Link ?? "<none>"}'; "
                        + $"condition='{item.Condition ?? "<none>"}'; parent condition='{item.ParentCondition ?? "<none>"}'; "
                        + $"metadata=[{string.Join("; ", item.Metadata.Select(metadata => $"{metadata.Name}={metadata.Value}"))}].",
                    Locations = [item.SourceLocation]
                })
                .Concat(projectItems.MissingTargetItems.Select((location, index) => new MigrationGuidanceFact
                {
                    Id = $"missing-target-item:{index}",
                    Summary = $"Target project-item coverage is still missing at '{location.Path}'; inspect the current evaluated kind, metadata and defining project rather than inferring coverage from a file on disk.",
                    Locations = [location]
                }))
                .ToList();
            return new()
            {
                Id = "UWMIG012",
                Category = "project-items",
                Priority = "required",
                Summary = "Resolve source Content or PRIResource items that could not be migrated deterministically",
                Reason = "Conditional, wildcard, external, metadata-bearing, missing, or non-Include source project items require explicit mechanical accounting. Use 'winapp-migrate uwp decide-project-item' to prove target coverage or record a constrained target-platform exclusion. This resolves deterministic accounting only and does not establish behavioral parity.",
                Locations = projectItems.UnresolvedItems
                .Concat(projectItems.MissingTargetItems)
                .ToList(),
                Guidance = new()
                {
                    ReasonCode = "project-items-require-evaluated-ownership",
                    Facts = facts,
                    Classification = new()
                    {
                        Status = "provisional",
                        Summary = "Source declarations and unresolved accounting are known; evaluated target ownership, metadata and defining origin determine the valid decision.",
                        Candidates =
                        [
                            new() { Type = "evaluated-target-coverage", Confidence = "medium", Reason = "The current target may already include the item through a proven SDK default or explicit declaration." },
                            new() { Type = "target-owned-replacement-or-disposition", Confidence = "medium", Reason = "External, conditional or expression-based source contracts may need copied content, a replacement or a constrained platform exclusion." }
                        ],
                        DiscriminatingTests = ["Use each cited project-item ID and reviewReason with mechanicalVerification.projectItems.decisionRequiredItems for the complete declaration.", "Compare evaluated FullPath, item kind, metadata and DefiningProject against the chosen strategy; file existence and an implicit include alone are not coverage proof."]
                    },
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = SdkDefaultItemStrategy,
                            Summary = "Account for a source item through a proven SDK default.",
                            Preconditions = ["The expected target path/kind and source metadata match an evaluated item defined by Microsoft.NET.Sdk default-item targets."],
                            Actions = ["Inspect the evaluated DefiningProject before choosing sdk-default-item; an implicit PRIResource from another SDK import is not automatically a supported Microsoft.NET.Sdk default.", "Preserve required metadata and use decide-project-item with the actual item ID, sdk-default-item, rationale and --target-path."],
                            Risks = ["Choosing a strategy from file extension or implicit inclusion can fail defining-origin checks or hide duplicate PRIResource entries."]
                        },
                        new()
                        {
                            Id = ExplicitTargetItemStrategy,
                            Summary = "Account for a target-owned explicit item declaration.",
                            Preconditions = ["A contained target project/import defines the expected target item and matching metadata."],
                            Actions = ["Inspect the actual defining project and remove or disable conflicting defaults only where needed; preserve other items.", "Record explicit-target-item with --target-path, --target-item-type and the actual contained --evidence-file when supplied; recheck duplicate PRIResource ownership."],
                            Risks = ["Adding Include on top of active defaults can create duplicate resources even when the file is present."]
                        },
                        new()
                        {
                            Id = CopiedLinkedContentStrategy,
                            Summary = "Preserve available external or absolute source content under the target.",
                            Preconditions = ["The source file is available and the source declaration's linked/expected package path is known."],
                            Actions = ["Copy unchanged bytes to the target-owned linked/expected location, retain required metadata and add the evaluated target item.", "Record copied-linked-content with the item ID, rationale, --target-path and --target-item-type; let the command check hashes and defining ownership."],
                            Risks = ["A Link path is not a source file; a genuinely missing source cannot be treated as a successful copy."]
                        },
                        new()
                        {
                            Id = TargetOwnedReplacementStrategy,
                            Summary = "Represent a source declaration through an explicit target-owned replacement.",
                            Preconditions = ["Conditional/wildcard/expression semantics or an intentional path/contract change require a replacement rather than byte-identical single-path accounting."],
                            Actions = ["Inspect the complete source declaration, conditions and consumers; implement the necessary target contract and matching evaluated ownership.", "Record target-owned-replacement with the target path/kind and rationale; review behavioral preservation separately from deterministic accounting."],
                            Risks = ["A replacement item is not proof that all source conditions, resources or runtime consumers are preserved."]
                        },
                        new()
                        {
                            Id = TargetNotRequiredStrategy,
                            Summary = "Record a constrained target-platform exclusion only with source-contract evidence.",
                            Preconditions = ["Authoritative platform evidence proves the source item is not applicable; required application behavior is not being omitted."],
                            Actions = [$"Use target-not-required with --reason-code {TargetPlatformNotApplicableReason} and an evidence-backed rationale; do not supply target path/kind/evidence-file for this disposition."],
                            Risks = ["Accepting a mechanical exclusion does not validate behavioral parity."]
                        },
                        new()
                        {
                            Id = IntentionallyNotMigratedStrategy,
                            Summary = "Record an unresolved intentional omission without pretending accounting is complete.",
                            Preconditions = ["An omission needs to be recorded for review, not accepted as a completed migration."],
                            Actions = ["Record intentionally-not-migrated with the actual rationale and preserve the outstanding implementation/review obligation."],
                            Risks = ["This strategy remains review-required and does not close UWMIG012."]
                        }
                    ],
                    ForbiddenShortcuts = ["Do not edit source evidence, remove source declarations, invent target coverage or choose exclusions solely to obtain a clean report.", "Do not treat every implicit PRIResource as sdk-default-item or add duplicate Includes without checking evaluated ownership."],
                    CompletionConditions = ["Every currently unresolved declaration has a valid accounted decision or remains explicitly unfinished.", "Refresh with uwp verify after item changes; inspect actual decision errors instead of retrying another label without repairing the defining ownership."]
                }
            };
        }

        private static MigrationTodo CreateTargetProjectGraphTodo(
            MigrationTargetProjectGraphVerification targetProjectGraph) => new()
            {
                Id = "UWMIG013",
                Category = "target-project-graph",
                Priority = "required",
                Summary =
                "Resolve target project ownership or portability issues",
                Reason =
                $"{targetProjectGraph.Issues.Count} target project issue(s) require contained, target-relative file ownership. Move nested projects outside the entry default-item root or add active exclusions/removals where applicable, and copy external file items under the migration target instead of depending on source-checkout or machine-specific paths.",
                Locations = targetProjectGraph.Issues
                .SelectMany(issue => issue.SamplePaths)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => new MigrationLocation
                {
                    Path = path
                })
                .ToList(),
                Guidance = new()
                {
                    ReasonCode = "target-project-graph-requires-contained-ownership",
                    Facts = targetProjectGraph.Issues.Select((issue, index) => new MigrationGuidanceFact
                    {
                        Id = $"target-project-issue:{index}",
                        Summary = $"{issue.Kind} ({issue.Severity}): entry='{issue.EntryProject}'; nested='{issue.NestedProject ?? "<none>"}'; "
                            + $"directory='{issue.NestedDirectory ?? "<none>"}'; kinds=[{string.Join(", ", issue.ItemKinds)}]; "
                            + $"sample paths=[{string.Join(", ", issue.SamplePaths)}]; generated paths=[{string.Join(", ", issue.GeneratedPaths)}]. "
                            + $"{issue.Reason} Required resolution: {issue.RequiredResolution} Samples are not an exhaustive ownership inventory.",
                        Locations = new[] { issue.EntryProject, issue.NestedProject }.OfType<string>()
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Select(path => new MigrationLocation { Path = path }).ToList()
                    }).ToList(),
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "restore-evaluated-project-graph",
                            Summary = "Restore trustworthy project evaluation before inferring ownership.",
                            Preconditions = ["A target-project-graph-incomplete issue reports failed evaluation, missing projects or uninspectable paths."],
                            Actions = ["Read the actual issue and evaluation error; repair required SDK/import/project/path prerequisites, then rerun uwp verify.", "Treat failed evaluation as unknown ownership, not evidence that the project has no items."],
                            Risks = ["Adding broad exclusions based on incomplete evaluation can silently remove required source."]
                        },
                        new()
                        {
                            Id = "separate-nested-project-ownership",
                            Summary = "Remove accidental entry-project ownership while retaining the nested library's intended items.",
                            Preconditions = ["Evaluated Compile/Page/ApplicationDefinition ownership shows the entry SDK unintentionally including nested project files or generated output."],
                            Actions = ["Inspect the cited entry and nested projects and all affected item kinds; move the nested project outside the entry default-item root or add active scoped removals/exclusions.", "Keep contained target-relative ProjectReferences and intentional linked-source/non-compilation sharing; rerun uwp verify and build the integrated graph."],
                            Risks = ["An inactive Remove or an overly broad exclusion can leave the collision or discard legitimate shared source; generated bin/obj files must not become application inputs."]
                        },
                        new()
                        {
                            Id = "contain-external-target-items",
                            Summary = "Bring required externally owned files or projects into the migration target.",
                            Preconditions = ["A target-external-file-items issue identifies missing, outside-root or unsafe target file/ProjectReference ownership."],
                            Actions = ["Use the issue's item kinds and sample identities to locate the actual defining project; inspect the full evaluated set, not just samples.", "Copy required source under the target with the intended bytes/metadata and update target-relative declarations/references; do not copy ordinary restored package internals into application source."],
                            Risks = ["A path edit alone can leave a source-checkout dependency, missing project or changed linked-item contract."]
                        }
                    ],
                    ForbiddenShortcuts = ["Do not delete nested projects, suppress graph checks or globally exclude required source to make the graph pass.", "Do not treat external sample paths as trusted target-owned evidence files or failed evaluation as proof of absence."],
                    CompletionConditions = ["Current uwp verify reports a passed or not-required target project graph with contained intended ownership.", "The integrated target build preserves required nested-project behavior; graph containment alone does not establish runtime parity."]
                }
            };

        private static MigrationTodo CreateNullTemplateSelectorTodo(
            List<NullTemplateSelectorFinding> findings,
            string? previousStatus)
        {
            var locations = findings
                .SelectMany(finding =>
                    finding.XamlLocations.Append(finding.CodeLocation))
                .DistinctBy(location => (location.Path, location.Line))
                .OrderBy(location => location.Path, StringComparer.OrdinalIgnoreCase)
                .ThenBy(location => location.Line)
                .ToList();
            var facts = new List<MigrationGuidanceFact>();
            foreach (var finding in findings)
            {
                facts.Add(new MigrationGuidanceFact
                {
                    Id = "selector-consumed-by-navigation-view",
                    Summary =
                        $"NavigationView.MenuItemTemplateSelector consumes {finding.SelectorType}.",
                    Locations = finding.XamlLocations
                });
                facts.Add(new MigrationGuidanceFact
                {
                    Id = "selector-has-null-fallback",
                    Summary =
                        $"{finding.SelectorType}.SelectTemplateCore has an explicit null or base-call spelling. Its base identity, return value and runtime reachability require review; a base call is not proof of null.",
                    Locations = [finding.CodeLocation]
                });
            }

            return new MigrationTodo
            {
                Id = "UWMIG014",
                Category = "navigation-view-item-template",
                Priority = "required",
                Status = string.IsNullOrWhiteSpace(previousStatus)
                    ? "pending"
                    : previousStatus,
                Summary = "Review a potentially reachable NavigationView selector fallback",
                Reason = "The syntactic selector/resource association and null/base-call spelling are provisional evidence, not proof of a runtime failure. Resolve the actual DataTemplateSelector base, effective resource scope and items reaching that branch. Preserve supported native presentation and non-null custom base behavior; change a fallback only when the selected WinUI version and reachable items require it.",
                Locations = locations,
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "navigation-view-selector-null-fallback",
                    Classification = ProvisionalClassification("Syntax alone does not prove selector base identity, null behavior or branch reachability.", "reachable-null-fallback", "custom-base-or-unreachable-fallback"),
                    Facts = facts,
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "preserve-native-items",
                            Summary = "Preserve NavigationView's native item and separator presentation while customizing only selected item types.",
                            Actions =
                            [
                                "Keep native NavigationView items and separators on their built-in presentation path.",
                                "Apply custom content through a container style or content-template path only for the selected item types."
                            ],
                            Preconditions =
                            [
                                "Only a subset of item types needs custom content."
                            ],
                            Risks =
                            [
                                "Replacing the whole item template can discard native NavigationView item behavior, layout, or separator presentation."
                            ]
                        },
                        new()
                        {
                            Id = "provide-non-null-default-template",
                            Summary = "Return an explicit non-null default DataTemplate for every fallback item.",
                            Actions =
                            [
                                "Define a default DataTemplate that represents the complete fallback item set.",
                                "Return that template instead of null or the base selector fallback."
                            ],
                            Preconditions =
                            [
                                "The fallback is proven reachable and null for actual consumed items, and those items intentionally share the same presentation."
                            ],
                            Risks =
                            [
                                "A generic fallback can flatten native item types, separators, accessibility, or selected-state visuals."
                            ]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not assume a generic TextBlock template preserves native NavigationView items or separators.",
                        "Do not replace the NavigationViewItem ControlTemplate to recreate selection visuals when a container ContentTemplate preserves the native item behavior.",
                        "Do not treat successful navigation as proof that selected-state visuals are correct.",
                        "Do not change a custom base fallback without resolving its identity, return behavior and reachable input types."
                    ],
                    CompletionConditions =
                    [
                        "The application starts without a null-template failure.",
                        "Native or default NavigationView items and separators retain their intended presentation.",
                        "The custom item type uses its intended template.",
                        "When selection is expected, evidence explicitly verifies the selected-state property or visual state."
                    ]
                }
            };
        }

        private static MigrationTodo CreateCoreWindowResidualTodo(
            List<MigrationLocation> locations,
            string? previousStatus) => new()
            {
                Id = "UWMIG015",
                Category = "core-window",
                Priority = "required",
                Status = string.IsNullOrWhiteSpace(previousStatus)
                ? "pending"
                : previousStatus,
                Summary = "Replace remaining UWP CoreWindow usage with API-specific WinUI desktop contracts",
                Reason = "Only an unambiguous CoreWindow.GetForCurrentThread().GetKeyState(...) call has a deterministic InputKeyboardSource replacement. Aliases, shadowed receivers, and other CoreWindow members require an explicit semantic decision.",
                Locations = locations,
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "core-window-usage-requires-semantic-port",
                    Facts =
                [
                    new()
                    {
                        Id = "core-window-residual-detected",
                        Summary = "Target C# still contains a direct, aliased, or ambiguous Windows.UI.Core.CoreWindow usage that was not safe to rewrite mechanically.",
                        Locations = locations
                    }
                ],
                    MechanicallyAppliedTransforms =
                [
                    new()
                    {
                        Id = "UWMIG-KEY-STATE",
                        Summary = "Unambiguous UWP CoreWindow.GetForCurrentThread().GetKeyState(...) calls are rewritten to fully qualified Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(...)."
                    }
                ],
                    CandidateStrategies =
                [
                    new()
                    {
                        Id = "resolve-key-state-receiver",
                        Summary = "Resolve aliases or shadowing, then use InputKeyboardSource for current-thread key state.",
                        Actions =
                        [
                            "Prove the receiver denotes Windows.UI.Core.CoreWindow rather than an application type or value.",
                            "Replace only the GetForCurrentThread().GetKeyState(...) operation with Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(...), preserving the original argument."
                        ],
                        Preconditions =
                        [
                            "The source operation reads the current thread's key state."
                        ],
                        Risks =
                        [
                            "Rewriting an ambiguous receiver can change application-owned behavior or fail to compile."
                        ]
                    },
                    new()
                    {
                        Id = "select-api-specific-window-contract",
                        Summary = "Port non-keyboard CoreWindow behavior to the WinUI desktop contract that owns the operation.",
                        Actions =
                        [
                            "Classify whether the operation needs a Microsoft.UI.Xaml.Window, AppWindow, HWND, XamlRoot, DispatcherQueue, or another API-specific service.",
                            "Pass or resolve that owner explicitly and verify the original lifecycle, threading, and multi-window behavior."
                        ],
                        Preconditions =
                        [
                            "The source CoreWindow member and its observable behavior have been identified."
                        ],
                        Risks =
                        [
                            "Treating all CoreWindow members as one window abstraction can change ownership, lifetime, coordinates, or thread affinity."
                        ]
                    }
                ],
                    ForbiddenShortcuts =
                [
                    "Do not globally replace CoreWindow with Microsoft.UI.Xaml.Window, AppWindow, or Window.Current.",
                    "Do not rewrite aliases or shadowed CoreWindow receivers without proving their symbol identity.",
                    "Do not classify CoreWindow keyboard state as a Dispatcher, Window.Current, or DisplayInformation residual.",
                    "Do not preserve a UWP CoreWindow call merely because the target compiles against an unrelated compatibility type."
                ],
                    CompletionConditions =
                [
                    "No Windows.UI.Core.CoreWindow usage or UWP CoreWindow alias remains in target code.",
                    "Every current-thread key-state read uses Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread with the original key argument.",
                    "Every other former CoreWindow operation uses an explicit API-specific WinUI desktop owner.",
                    "Affected keyboard, threading, lifecycle, and multi-window behavior is verified on every reachable path."
                ]
                }
            };

        private static MigrationTodo CreatePickerResidualTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG016",
                Category = "system-picker",
                Priority = "required",
                Summary = "Resolve picker identity and preserve selection/cancellation behavior",
                Reason = "Picker-like syntax is provisional. Confirm the actual API and SDK/deployment profile: Windows.Storage.Pickers may require HWND initialization and delegated system UI, whereas Windows App SDK or application-owned pickers have different contracts. Preserve opening, selection, cancellation and app-owned state; UIA structure does not prove picker result behavior.",
                Locations = locations,
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "system-picker-requires-delegated-window-evidence",
                    Facts = [new() { Id = "picker-api-detected", Summary = "Source contains picker-like names, not yet a proven Windows PickerHost identity.", Authority = "provisional-detection", Locations = locations }],
                    Classification = new()
                    {
                        Status = "provisional",
                        Summary = "Resolve API identity and deployment/version before selecting a strategy.",
                        Candidates = [new() { Type = "windows-storage-picker", Confidence = "low", Reason = "Name spelling alone does not prove WinRT binding." }, new() { Type = "other-picker-contract", Confidence = "low", Reason = "The receiver could be a Windows App SDK or application-owned type." }],
                        DiscriminatingTests = ["Resolve the type symbol against the actual selected target SDK and inspect the call's owner and initialization contract."]
                    },
                    CandidateStrategies = [new()
                {
                    Id = "preserve-picker-with-explicit-owner", Summary = "Initialize a confirmed Windows.Storage.Pickers flow using its actual owning Window's HWND when required.",
                    Preconditions = ["Type identity, selected SDK/profile and HWND initialization requirements are proven."],
                    Actions = ["Resolve the initiating Window, initialize the supported picker and preserve select/cancel and restoration semantics."],
                    Risks = ["A wrong owner breaks modality; delegated selection/cancellation require specialized or human validation."]
                }],
                    ForbiddenShortcuts = ["Do not remove the app-owned surface that launches the picker because PickerHost runs in another process.", "Do not authorize arbitrary external-process windows as migration evidence.", "Do not represent picker selection, cancellation, or restoration as machine-verified UI Surface Parity."],
                    CompletionConditions = ["The actual picker type and SDK/profile are documented.", "The app-owned launch surface is inventoried before seal-contract.", "Owner initialization follows the resolved API's contract.", "Selection and cancellation behavior are reported as separate human or specialized validation work."]
                }
            };

        private static MigrationTodo CreateUwpCompatibilityTodo(
            List<MigrationUwpResidual> residuals) => new()
            {
                Id = "UWMIG017",
                Category = "target-uwp-compatibility",
                Priority = "required",
                Summary = "Remove incompatible UWP APIs and project settings from the desktop target.",
                Reason = "Current target source inspection found incompatible UWP contracts; TODO labels and UI surface proof do not clear them.",
                Locations = residuals.Select(issue => issue.Location).ToList(),
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "incompatible-target-uwp-residue",
                    Facts = residuals.Select((issue, index) => new MigrationGuidanceFact
                    {
                        Id = $"uwp-residue-{index + 1}",
                        Summary = $"{issue.RuleId}: {issue.Reason} {issue.RequiredResolution}",
                        Locations = [issue.Location]
                    }).ToList(),
                    CompletionConditions = ["The current target source and project files contain no known incompatible UWP contracts."],
                    CompletionChecks =
                [
                    new()
                    {
                        Id = "current-target-uwp-compatibility",
                        Summary = "Current target files pass the incompatible UWP residue check.",
                        VerificationKind = "target-uwp-compatibility",
                        Target = "target-source",
                        Expected = "passed"
                    }
                ]
                }
            };

        private static MigrationTodo CreateSourceBuildContractTodo(
            List<MigrationLocation> locations) => new()
            {
                Id = "UWMIG018",
                Category = "source-build-contract",
                Priority = "required",
                Summary = "Resolve preserved source build ownership and custom build controls",
                Reason = "Files with uncertain source Compile/Page ownership, startup collisions and source build-control files are preserved as references, not activated by target SDK globs. Source exclusion properties, conditional/default-item switches and custom build controls prevent inference of default Compile ownership. Custom imports/properties require a target-owned semantic decision, not decide-project-item.",
                Locations = locations.DistinctBy(location => (location.Path, location.Line)).ToList(),
                Guidance = new MigrationRepairGuidance
                {
                    ReasonCode = "source-build-contract-requires-review",
                    Facts = locations.Select((location, index) => new MigrationGuidanceFact
                    { Id = $"preserved-source-build:{index}", Summary = $"Target-relative reference '{location.Path}' preserves source build intent; it is not an active target build item. Review the original declaration at the cited line before deciding target ownership.", Locations = [location] }).ToList(),
                    CompletionConditions = ["Inspect every preserved declaration/file, retain its intended active or inactive ownership, and implement required custom build behavior in the target without changing the source evidence."],
                    ForbiddenShortcuts = ["Do not compile every preserved file or copy Directory.Build files merely to silence this TODO.", "Do not delete source behavior or change source conditions to manufacture successful accounting."],
                    CompletionChecks = [new() { Id = "source-build-contract-review", Summary = "The source build declarations have evidence-backed target ownership decisions.", VerificationKind = "todo-resolution-evidence", Target = "UWMIG018", Expected = "terminal-with-evidence" }]
                }
            };

        private static MigrationTodo CreateUncertainNamespaceTextTodo(
            List<MigrationLocation> locations,
            string fingerprint,
            MigrationTodo? previous)
        {
            var factSummary = $"Namespace-like strings/data remain unchanged; no semantic type binding was inferred. Current text fingerprint: {fingerprint}";
            return new MigrationTodo
            {
                Id = "UWMIG019",
                Category = "uncertain-type-text",
                Priority = "recommended",
                Status = previous?.Guidance?.Facts.FirstOrDefault(fact => fact.Id == "unchanged-namespace-like-text")?.Summary == factSummary ? previous.Status : "pending",
                Summary = "Distinguish unchanged business text from reflection/serialized type contracts",
                Reason = "Namespace-like data and C# literal values were preserved unchanged. Spelling alone proves neither a type reference nor a migration failure; inspect actual consumers before changing any value.",
                Locations = locations,
                Guidance = new()
                {
                    ReasonCode = "namespace-text-is-not-type-identity",
                    Classification = ProvisionalClassification("Trace actual consumers before interpreting preserved data as runtime type names.", "runtime-type-contract", "ordinary-business-data"),
                    Facts = [new() { Id = "unchanged-namespace-like-text", Summary = factSummary, Authority = "provisional-detection", Locations = locations }],
                    ForbiddenShortcuts = ["Do not rename business keys, messages, documentation or serialized identities just to clear a namespace substring.", "Do not assume JSON fields named type are reflection contracts."],
                    CompletionConditions = ["Identify actual reflection/type-lookup consumers if any; change only proven platform contracts and preserve serialized compatibility.", "For ordinary business data, resolve with no-change rationale and evidence."],
                    CompletionChecks = [new() { Id = "type-text-consumer-review", Summary = "Evidence distinguishes business text from runtime type contracts.", VerificationKind = "todo-resolution-evidence", Target = "UWMIG019", Expected = "terminal-with-evidence" }]
                }
            };
        }

        private static MigrationTodo CreateTargetSupportProfileTodo(
            MigrationLocation location,
            string targetFramework,
            string targetPlatformMinVersion,
            string sdkVersion,
            string windowsPackageType,
            bool scaffoldManifestPresent) => new()
            {
                Id = "UWMIG020",
                Category = "target-support-profile",
                Priority = "required",
                Summary = "Confirm the scaffold's versioned SDK, minimum OS and deployment contract",
                Reason = "The official winui template owns target infrastructure; source UWP SDK/deployment assumptions are not copied. Resolve version-dependent feature support and packaged/unpackaged behavior against this actual target before choosing platform strategies.",
                Locations = [location],
                Guidance = new()
                {
                    ReasonCode = "target-sdk-and-deployment-profile-review",
                    Facts = [new()
                {
                    Id = "selected-target-profile",
                    Summary = $"TargetFramework={targetFramework}; TargetPlatformMinVersion={targetPlatformMinVersion}; WindowsAppSDK={sdkVersion}; WindowsPackageType={windowsPackageType}; scaffoldManifestPresent={scaffoldManifestPresent}. These are declared template facts, not evaluated feature-support claims.",
                    Locations = [location]
                }],
                    ForbiddenShortcuts = ["Do not infer universal unsupported APIs from historical documentation.", "Do not make optional MVVM, HTTP, navigation, binding or MessageDialog-to-ContentDialog modernization mandatory.", "Do not change deployment merely to bypass a build or verification failure."],
                    CompletionConditions = ["Record evaluated SDK/minimum OS/deployment values and check source constraints.", "Verify each feature against that version/profile; packaged/unpackaged activation and versioned background/OAuth/capture or experimental support require their own supported contracts."],
                    CompletionChecks = [new() { Id = "target-profile-review", Summary = "The actual target profile and source constraints have evidence-backed decisions.", VerificationKind = "todo-resolution-evidence", Target = "UWMIG020", Expected = "terminal-with-evidence" }]
                }
            };

        private static MigrationTodo CreateSourceInspectionCoverageTodo(
            IReadOnlyList<string> uninspectedSourcePaths) => new()
            {
                Id = "UWMIG022",
                Category = "source-inspection-coverage",
                Priority = "required",
                Summary = "Resolve source paths not safely inspected by the mechanical inventory",
                Reason = "Reparse-point children are not traversed. File accounting covers inventoried eligible paths, not opaque descendants or byte/runtime equivalence; full source coverage cannot be claimed.",
                Locations = [new() { Path = ".uwp-source" }],
                Guidance = new()
                {
                    ReasonCode = "source-reparse-path-not-inspected",
                    Facts = [new() { Id = "opaque-original-source-paths", Summary = $"Original source-root paths not inspected: {string.Join(", ", uninspectedSourcePaths)}. No target file or preserved byte snapshot exists for these paths.", Authority = "provisional-detection" }],
                    CompletionConditions = ["Review the original-source-root paths and provide ordinary contained source files for any required behavior, or an evidence-backed explicit exclusion; do not follow links implicitly."],
                    CompletionChecks = [new() { Id = "source-inspection-scope-review", Summary = "Opaque source paths have evidence-backed coverage decisions.", VerificationKind = "todo-resolution-evidence", Target = "UWMIG022", Expected = "terminal-with-evidence" }]
                }
            };

        private static MigrationTodo CreateUnresolvedApiIdentityTodo(
            List<MigrationLocation> locations,
            List<MigrationGuidanceFact> facts,
            string? previousStatus) => new()
            {
                Id = "UWMIG023",
                Category = "unresolved-api-identity",
                Priority = "required",
                Status = previousStatus ?? "pending",
                Summary = "Resolve ambiguous current-window/view receiver identities",
                Reason = "Unqualified current-window/view-like syntax has no confirmed platform binding. Resolve the original and target types, dependency/alias/inheritance context and SDK profile before choosing a port; an application-owned API may require no change.",
                Locations = locations,
                Guidance = new()
                {
                    ReasonCode = "api-spelling-does-not-prove-platform-identity",
                    Facts = facts,
                    Classification = ProvisionalClassification("The API spelling is unresolved, not a confirmed incompatible-platform finding.", "platform-current-view-contract", "application-owned-api"),
                    CandidateStrategies =
                    [
                        new()
                        {
                            Id = "confirm-platform-binding-and-route-by-use",
                            Summary = "Prove the source and target bindings, then choose the desktop contract from the observed consumer rather than the API spelling.",
                            Preconditions = ["Receiver identity is established from actual declarations/references and the selected SDK/deployment profile, not solely these syntax hints."],
                            Actions =
                            [
                                "Inspect each cited operation and direct-result consumer with its applicable imports, aliases, hiding/inherited members and referenced-project context. Compare original and target declarations; current target hints do not prove the original binding.",
                                "For Content, Activate and navigation, connect the actual live window, activation payload, frame and back handling; reuse UWMIG004/UWMIG007 and relevant UWMIG017 guidance where present.",
                                "For Bounds/Content used by rendering and DisplayInformation consumed for scale, share the same element/window and unit analysis with UWMIG007/UWMIG009. Preserve logical versus physical dimensions and rendering readiness; do not independently repeat that investigation for 023.",
                                "For CoreWindow key-state reads or event subscriptions, reuse UWMIG015 where applicable; distinguish key-state queries from event routing and preserve modifiers, ordering and subscription lifetime.",
                                "For title-bar members, establish the corresponding Window/AppWindow and the profile-specific title-bar contract and readiness; do not select a global window from proximity alone.",
                                "For DataTransferManager, inspect the supported desktop sharing entry and the actual window association, DataRequested consumers, delayed data/deferrals and subscription lifetime. Other current-view APIs require their own consumer/profile analysis.",
                                "Reference the same concrete findings across relevant existing TODOs; this is investigation reuse, not an instruction to create new TODOs, bypass a confirmed residual or declare behavior verified."
                            ],
                            Risks = ["A nearby Window-spelled field is only a candidate, not proof of the correct owner; a singleton replacement can mix windows or alter lifecycle and behavior."]
                        },
                        new()
                        {
                            Id = "retain-proven-application-owned-contract",
                            Summary = "Keep an application-owned API when actual binding and consumer evidence show that no platform port is needed.",
                            Preconditions = ["The binding resolves to the actual application/dependency declaration and its consumers, not merely an unrelated same-named class."],
                            Actions = ["Record the relevant declaration, alias/value/inheritance context and unchanged consumer behavior. Keep unrelated qualified platform findings actionable."],
                            Risks = ["A same-short-name declaration elsewhere does not establish this receiver's identity."]
                        },
                        new()
                        {
                            Id = "investigate-unresolved-binding",
                            Summary = "Resolve missing dependency or scope information before choosing a rewrite.",
                            Preconditions = ["The available syntax/dependency inventory cannot establish the receiver's source and target identities."],
                            Actions = ["Inspect missing references, global/lexical aliases, partial/base members and the actual project/SDK profile. Hand off unresolved identity explicitly instead of treating compilation, a using directive or a business lookalike as proof."],
                            Risks = ["Incomplete references or generated/conditional code can hide the actual binding; syntax hints are not a compiler semantic model."]
                        }
                    ],
                    ForbiddenShortcuts =
                    [
                        "Do not rewrite a business API or suppress a qualified platform finding solely because another class has the same short name.",
                        "Do not choose an owner solely from field names, lexical proximity or a global current-window singleton; preserve the actual window association.",
                        "Do not treat current target syntax, a using directive or bookkeeping status as original binding or runtime verification."
                    ],
                    CompletionConditions =
                    [
                        "Each affected occurrence has an evidence-backed binding decision and the applicable source consumer contract is preserved, or uncertainty is explicitly handed off without a compatibility claim.",
                        "Reuse overlapping window/display/keyboard investigation while preserving every affected operation and owner; reviewing 023 does not clear unrelated mechanical findings."
                    ],
                    CompletionChecks = [new() { Id = "api-binding-review", Summary = "Actual original/target receiver bindings and required behavior have evidence-backed decisions.", VerificationKind = "todo-resolution-evidence", Target = "UWMIG023", Expected = "terminal-with-evidence" }]
                }
            };

        private static MigrationGuidanceClassification ProvisionalClassification(
            string summary, string platform, string other) => new()
            {
                Status = "provisional",
                Summary = summary,
                Candidates = [new() { Type = platform, Confidence = "low", Reason = "Syntactic detection is not runtime/type/context proof." }, new() { Type = other, Confidence = "low", Reason = "Application-owned or unreachable behavior may require no change." }],
                DiscriminatingTests = ["Resolve original and current bindings and the actual SDK/deployment profile, then inspect reachable callers and validate the intended behavior."]
            };
    }
}
