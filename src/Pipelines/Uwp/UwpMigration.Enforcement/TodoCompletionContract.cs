// Copyright (c) Microsoft Corporation and Contributors. All rights reserved.
// Licensed under the MIT License.

using UwpMigration.Contracts;

namespace UwpMigration.Enforcement;

internal static class TodoCompletionContract
{
    internal static bool IsMachineCheck(MigrationCompletionCheck check) =>
        check.VerificationKind is "surface-check" or "surface-binding" &&
            (check.AssertionIds.Count == 0 || check.AssertionIds.Any(id => id != "uia-structure-match")) ||
        check.VerificationKind is "build-attestation" or "target-uwp-compatibility" ||
        check.VerificationKind == "report-field" &&
            check.Target == "mechanicalVerification.targetProjectGraph.status";
}
